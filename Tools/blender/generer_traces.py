"""Ce que les grandes bêtes laissent derrière elles : trois petites scènes au sol, à lire en s'approchant (Assets/Models/Generated/traces).

Une unité vaut un mètre, Z en haut. Usage : blender -b -P generer_traces.py -- [noms…]
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import generer_decor as decor  # noqa: E402
from generer_decor import Builder, cylinder, prism  # noqa: E402
from generer_village_vivant import rod  # noqa: E402
from mathutils import Vector  # noqa: E402

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Models", "Generated", "traces")
decor.PALETTE.update({
    "terre_t": ((.105, .066, .040), 1.0), "terre_t_b": ((.150, .098, .060), 1.0), "ecorce_t": ((.120, .078, .048), 1.0), "aubier": ((.520, .360, .190), 1.0), "aubier_b": ((.420, .270, .130), 1.0),
    "pousse": ((.200, .360, .090), 1.0), "ambre_t": ((.900, .400, .040), .15), "ambre_t_b": ((.720, .260, .020), .15), "cire": ((.680, .440, .120), .7), "cire_b": ((.520, .310, .070), .7), "aile": ((.420, .520, .620), .2),
    "roc_t": ((.270, .275, .290), 1.0), "roc_t_b": ((.200, .205, .225), 1.0), "brule": ((.022, .021, .026), 1.0), "brule_b": ((.060, .055, .062), 1.0), "foudre_t": ((.350, .720, 1.0), .3),
})
decor.EMISSIVE.update({"ambre_t": .5, "ambre_t_b": .3, "foudre_t": 2.6})


def mound(b, x, y, r, h, mat, sides=7):
    cylinder(b, x, y, -.08, h, r, mat, segments=sides, top_radius=r * .45)


def furrow(b, start, way, length, rng):
    """Un sillon de défense : deux bourrelets de terre retournée."""
    side = Vector((-way.y, way.x, 0))
    n = int(length / .32)
    for k in range(n):
        at = start + way * (k * .32) + side * math.sin(k * .5) * .10
        for s in (-1, 1):
            p = at + side * s * rng.uniform(.20, .27)
            mound(b, p.x, p.y, rng.uniform(.13, .21), rng.uniform(.06, .15), "terre_t" if (k + s) % 3 else "terre_t_b")


def root():
    """Un tronc arraché à hauteur d'épaule, la terre labourée, et des pousses neuves dans l'empreinte."""
    b = Builder()
    rng = random.Random(3)
    cylinder(b, 0, 0, -.2, .95, .46, "ecorce_t", segments=9, top_radius=.36)
    cylinder(b, 0, 0, .93, 1.0, .33, "aubier", segments=9, top_radius=.28)
    for k in range(9):
        a = k / 9 * math.tau
        rod(b, (math.cos(a) * .27, math.sin(a) * .27, .92), (math.cos(a) * .24, math.sin(a) * .24, 1.05 + rng.uniform(.05, .55)), .085, "aubier" if k % 2 else "aubier_b", r1=.008, sides=4)
    for k in range(6):
        a = k / 6 * math.tau + .3
        rod(b, (math.cos(a) * .34, math.sin(a) * .34, .16), (math.cos(a) * .92, math.sin(a) * .92, -.06), .12, "ecorce_t", r1=.05, sides=5)
    # Le reste du tronc, couché plus loin.
    rod(b, (.75, 1.05, .26), (2.9, 1.95, .24), .32, "ecorce_t", r1=.25, sides=8)
    rod(b, (.62, .995, .26), (.76, 1.055, .26), .20, "aubier", r1=.30, sides=8)
    for k in range(3):
        rod(b, (1.4 + k * .5, 1.35 + k * .2, .4), (1.55 + k * .55, 1.0 + k * .25, .95 - k * .15), .06, "ecorce_t", r1=.02, sides=5)
    furrow(b, Vector((-2.6, -.95, 0)), Vector((.96, .28, 0)).normalized(), 2.2, rng)
    furrow(b, Vector((-2.4, -1.75, 0)), Vector((.96, .28, 0)).normalized(), 2.8, rng)
    # Deux empreintes fourchues, d'où repousse déjà quelque chose.
    for x, y in ((1.15, -1.0), (2.05, -.55)):
        for s in (-1, 1):
            mound(b, x + s * .16, y, .17, .035, "terre_t_b", 6)
        for k in range(4):
            a = k / 4 * math.tau + x
            stem = Vector((x + math.cos(a) * .14, y + math.sin(a) * .14, 0))
            top = stem + Vector((math.cos(a) * .10, math.sin(a) * .10, rng.uniform(.26, .44)))
            rod(b, stem, top, .016, "pousse", sides=4)
            for s in (-1, 1):
                prism(b, [top, top + Vector((s * .11, .04, .06)), top + Vector((s * .15, 0, .13)), top + Vector((s * .05, -.03, .10))], Vector((0, .012, .006)), "pousse")
    return b


def amber():
    """Une flaque d'ambre encore tiède, des morceaux de rayon, une aile prise dedans."""
    b = Builder()
    rng = random.Random(5)
    for x, y, r in ((0, 0, .95), (.85, .35, .55), (-.75, -.55, .5), (-.35, .85, .38), (1.35, -.35, .26)):
        cylinder(b, x, y, -.03, .055, r, "ambre_t" if r > .5 else "ambre_t_b", segments=11, top_radius=r * .86)
    for k in range(9):
        a, d = rng.uniform(0, math.tau), rng.uniform(.2, 1.1)
        cylinder(b, math.cos(a) * d, math.sin(a) * d, .03, rng.uniform(.10, .19), rng.uniform(.06, .13), "ambre_t", segments=7, top_radius=.03)

    def comb(cx, cy, yaw, tilt, rows, cols):
        """Un pan de rayon : des alvéoles côte à côte, dressé de travers."""
        across = Vector((math.cos(yaw), math.sin(yaw), 0))
        up = Vector((-math.sin(yaw) * math.sin(tilt), math.cos(yaw) * math.sin(tilt), math.cos(tilt)))
        out = across.cross(up)
        for i in range(rows):
            for j in range(cols):
                if (i, j) in ((rows - 1, 0), (rows - 1, cols - 1)):
                    continue
                c = Vector((cx, cy, .02)) + across * ((j - cols / 2) * .30 + (i % 2) * .15) + up * (i * .26 + .12)
                rod(b, c - out * .09, c + out * .09, .17, "cire" if (i + j) % 2 else "cire_b", sides=6)
                rod(b, c + out * .085, c + out * .10, .115, "ambre_t_b" if (i * 3 + j) % 4 else "brule_b", sides=6)
    comb(-.15, .30, .35, .22, 4, 4)
    comb(1.05, -.75, 2.1, -.5, 3, 3)
    comb(-1.35, .25, 1.2, 1.1, 2, 3)
    # L'aile : longue, nervurée, plantée dans la résine.
    foot = Vector((.35, -.45, .05))
    outline = [Vector((0, 0, 0)), Vector((.20, -.05, .45)), Vector((.30, -.12, .95)), Vector((.20, -.18, 1.35)), Vector((.02, -.16, 1.25)), Vector((-.10, -.08, .70))]
    prism(b, [foot + p for p in outline], Vector((0, .018, 0)), "aile")
    for tip in (outline[2], outline[3], outline[4]):
        rod(b, foot, foot + tip, .016, "brule_b", r1=.008, sides=4)
    return b


def storm():
    """Un rocher fendu net, le bleu encore au fond de la fente, l'herbe brûlée en étoile."""
    b = Builder()
    rng = random.Random(8)
    for k in range(9):
        a, long = k / 9 * math.tau + rng.uniform(-.12, .12), rng.uniform(1.5, 2.5)
        way, side = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0))
        bend = way * long * .55 + side * rng.uniform(-.2, .2)
        prism(b, [side * .22, -side * .22, bend - side * .13, bend + side * .13], Vector((0, 0, .022)), "brule")
        prism(b, [bend + side * .13, bend - side * .13, way * long], Vector((0, 0, .022)), "brule")
    cylinder(b, 0, 0, -.05, .03, .85, "brule", segments=10, top_radius=.8)

    def half(s):
        """Une moitié de rocher, penchée vers l'extérieur."""
        base = [(.07, -.62), (.55, -.60), (.92, -.10), (.72, .48), (.07, .62)]
        top = [(.16, -.34), (.40, -.36), (.62, -.06), (.50, .26), (.16, .36)]
        lean, high = .16, 1.35 if s > 0 else 1.05
        lower = [Vector((s * x, y, -.12)) for x, y in base]
        upper = [Vector((s * (x + lean), y, high * (1 - .10 * k))) for k, (x, y) in enumerate(top)]
        verts = [b.bm.verts.new(p) for p in lower + upper]
        n = len(base)
        faces = [tuple(range(n))[::-1], tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
        if s < 0:
            faces = [f[::-1] for f in faces]
        b.solid(verts, faces, lambda k: "roc_t" if k % 2 else "roc_t_b")
        # Des veines de lumière sur la cassure.
        for y in (-.32, .02, .30):
            x = s * .075
            rod(b, (x, y, .02), (x + s * .05, y + .10, .42), .028, "foudre_t", sides=4)
            rod(b, (x + s * .05, y + .10, .42), (x + s * .10, y - .04, .86), .022, "foudre_t", r1=.006, sides=4)
    half(1)
    half(-1)
    for k in range(9):
        a, d = rng.uniform(0, math.tau), rng.uniform(1.1, 2.0)
        x, y, r = math.cos(a) * d, math.sin(a) * d, rng.uniform(.10, .24)
        cylinder(b, x, y, -.05, r * 1.1, r, "roc_t" if k % 2 else "roc_t_b", segments=5, top_radius=r * .5)
    # Une pointe de corne, restée là.
    rod(b, (1.25, -.95, .02), (1.42, -.80, .30), .10, "foudre_t", r1=.07, sides=6)
    rod(b, (1.42, -.80, .30), (1.70, -.78, .46), .07, "foudre_t", r1=.01, sides=6)
    return b


def footprint():
    """Un seul pas dans la terre, la pointe vers +Y : le jeu en sème une file et les tourne vers la suite de la piste."""
    b = Builder()
    for off, r in ((-.17, .13), (.02, .12), (.17, .16)):
        cylinder(b, 0, off, -.12, .045, r * 1.45, "terre_t_b", segments=8, top_radius=r * 1.2)
    for off, r in ((-.17, .13), (.02, .11), (.17, .16)):
        cylinder(b, 0, off, -.12, .056, r, "brule", segments=8, top_radius=r)
    return b


def scuffle():
    """Terre piétinée, touffes de poils, un bout de lame : ça s'est battu ici."""
    b, rng = Builder(), random.Random(43)
    for k in range(13):
        a, d = rng.uniform(0, math.tau), rng.uniform(.1, 1.25)
        x, y, r = math.cos(a) * d, math.sin(a) * d, rng.uniform(.12, .26)
        cylinder(b, x, y, -.05, rng.uniform(.03, .08), r, "terre_t" if k % 3 else "terre_t_b", segments=6, top_radius=r * .75)
    rod(b, (.35, -.25, .04), (.78, .10, .13), .035, "roc_t", r1=.012, sides=4)
    rod(b, (.20, -.37, .03), (.35, -.25, .04), .04, "aubier_b", sides=5)
    return b


def spilled():
    """Des affaires semées en route : une pomme, un gobelet, un baluchon crevé."""
    b = Builder()
    mound(b, 0, 0, .26, .26, "aubier_b", sides=8)
    cylinder(b, 0, 0, .22, .36, .10, "aubier", segments=7, top_radius=.15)
    for x, y in ((.48, .12), (.62, -.22), (.30, -.46), (-.44, .30)):
        cylinder(b, x, y, -.01, .07, .05, "cire", segments=7, top_radius=.085)
        cylinder(b, x, y, .07, .13, .085, "cire", segments=7, top_radius=.03)
    rod(b, (-.42, -.30, .08), (-.62, -.42, .08), .085, "aubier", r1=.105, sides=7)
    return b


MODELS = {"trail_steps": footprint, "trail_scuffle": scuffle, "trail_spilled": spilled, "trace_root": root, "trace_amber": amber, "trace_storm": storm}

if __name__ == "__main__":
    only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    os.makedirs(OUT, exist_ok=True)
    for name, build in MODELS.items():
        if not only or name in only:
            bpy.ops.wm.read_factory_settings(use_empty=True)
            decor.export(build().finish(name), os.path.join(OUT, name + ".glb"))
