"""Le culte et les croyances : les sanctuaires couverts d'Élumine (déesse de la lumière), ses haltes à ciel ouvert au bord
des routes, sa statue géante de la capitale, et les petits autels des dieux sans religion.

1 unité = 1 m, la face vers +Y (vers -Z dans le jeu). Les pieds descendent sous le sol : rien ne flotte sur une pente.
Tout est inventé (règle du projet) : ni croix, ni croissant, ni étoile, ni clocher, ni pierres empilées, ni drapeaux de
prière, ni voile, ni ailes, ni auréole sur la statue. Une forme qui rappellerait une vraie religion ou une vraie croyance n'a pas sa place ici.

Usage : blender -b -P generer_autels.py
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import generer_decor as decor  # noqa: E402
from generer_decor import Builder, add_rock, box, cylinder, lantern, prism  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Models", "Generated", "cults")
DEEP = 1.0   # ce qui reste sous terre

decor.PALETTE.update({
    "pierre_claire": ((.400, .372, .320), 1.0), "pierre_claire_b": ((.330, .306, .268), 1.0),
    "toit_miel": ((.300, .165, .055), 1.0), "toit_miel_b": ((.240, .128, .044), 1.0), "peau_pierre": ((.420, .385, .325), 1.0),
    "dorure": ((.62, .40, .10), .35), "chapeau": ((.250, .120, .050), 1.0), "chapeau_b": ((.330, .180, .080), 1.0),
    "filet": ((.250, .205, .135), 1.0), "liege": ((.420, .235, .110), 1.0), "eau_claire": ((.040, .150, .170), .15),
    "botte": ((.130, .066, .036), .9), "semelle": ((.050, .036, .028), 1.0), "roseau": ((.330, .275, .120), 1.0),
    "roseau_b": ((.245, .215, .095), 1.0), "creux": ((.020, .016, .014), 1.0), "corde": ((.300, .225, .130), 1.0),
})


def rod(b, start, end, r0, r1, mat, sides=6):
    """Bâton ou corde entre deux points."""
    axis = end - start
    u = axis.orthogonal().normalized()
    v = axis.normalized().cross(u)
    verts = [b.bm.verts.new(c + (u * math.cos(i / sides * math.tau) + v * math.sin(i / sides * math.tau)) * r) for c, r in ((start, r0), (end, r1)) for i in range(sides)]
    faces = [tuple(range(sides)), tuple(range(2 * sides - 1, sides - 1, -1))] + [(i, (i + 1) % sides, sides + (i + 1) % sides, sides + i) for i in range(sides)]
    b.solid(verts, faces, lambda k: mat)


def bowl(b, x, y, z, radius, height, mat, inside=None):
    """Coupe ouverte : on voit le fond."""
    n = 10
    rings = ((radius * .45, 0), (radius, height), (radius * .84, height), (radius * .45, height * .35))
    verts = [b.bm.verts.new((x + math.cos(i / n * math.tau) * r, y + math.sin(i / n * math.tau) * r, z + h)) for r, h in rings for i in range(n)]
    faces = [tuple(range(n)), tuple(range(4 * n - 1, 3 * n - 1, -1))]
    faces += [(k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i) for k in range(3) for i in range(n)]
    b.solid(verts, faces, lambda k: mat)
    if inside:
        cylinder(b, x, y, z + height * .36, z + height * .78, radius * .5, inside, segments=n, top_radius=radius * .74)


def spire():
    """Des lames de pierre claire en spirale, de plus en plus hautes, autour d'une vasque dorée. À ciel ouvert."""
    rng, b = random.Random(7), Builder()
    blades = 14
    for i in range(blades):
        t = i / (blades - 1)
        a = math.radians(108 + 318 * t)
        r, high = 5.2 - 1.7 * t, .55 + 5.0 * t ** 1.35
        out, side = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0))
        width, thick, lean = .52 + .10 * t, .17 + .05 * t, -.075 * high
        slope = .34 + .55 * t
        def at(s, o, z):
            return out * (r + o + lean * max(z, 0) / high) + side * s + Vector((0, 0, z))
        # Une lame : large au pied, plus fine en haut, coupée en biais. Le biais monte dans le sens de la spirale.
        foot, top = width * 1.12, width * .86
        def blade(z0, z1, z2, mat, grow=0.0):
            low = [at(s * (foot + (top - foot) * max(z0, 0) / high) , o * (thick + grow), z0) for s, o in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
            up = [at(s * (top + grow), o * (thick * .8 + grow), z1 if s < 0 else z2) for s, o in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
            verts = [b.bm.verts.new(p) for p in low + up]
            b.solid(verts, [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], lambda k: mat)
        blade(-DEEP, high - slope, high, "pierre_claire" if i % 3 else "pierre_claire_b")
        # La tranche dorée prend le premier et le dernier rayon du jour.
        cap = [at(s * (top + .035), o * (thick * .8 + .035), z) for z in (0, 1) for s, o in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        for k, p in enumerate(cap):
            s = -1 if k % 4 in (0, 3) else 1
            p.z = (high - slope if s < 0 else high) + (.10 if k >= 4 else -.06)
        verts = [b.bm.verts.new(p) for p in cap]
        b.solid(verts, [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], lambda k: "dorure")
        # Un éclat de pierre au pied, de loin en loin.
        if i % 4 == 1:
            p = out * (r + .55) + side * rng.uniform(-.3, .3)
            add_rock(b, Vector((p.x, p.y, .02)), rng.uniform(.14, .22), rng, "pierre_claire_b", .7)
    # Dalles en éventail, puis la vasque.
    for ring, (r0, r1, n) in enumerate(((.95, 1.75, 9), (1.82, 2.75, 13))):
        for k in range(n):
            a0, a1 = (k + .04) / n * math.tau + ring * .2, (k + .96) / n * math.tau + ring * .2
            if ring and rng.random() < .22:
                continue
            quad = [Vector((math.cos(a) * r, math.sin(a) * r, -DEEP * .6)) for a, r in ((a0, r0), (a0, r1), (a1, r1), (a1, r0))]
            prism(b, quad, Vector((0, 0, DEEP * .6 + .05 + rng.uniform(0, .035))), "pierre_claire_b" if rng.random() < .35 else "pierre_claire")
    cylinder(b, 0, 0, -DEEP, .16, .86, "pierre_claire_b", segments=12, top_radius=.80)
    cylinder(b, 0, 0, .16, .86, .30, "pierre_claire", segments=8, top_radius=.20)
    bowl(b, 0, 0, .84, .62, .32, "dorure", "lueur")
    return b.finish("spire")


def roots():
    """Ceux des Racines : une souche creuse sous un chapeau de champignon, une coupe de glands à l'intérieur."""
    rng, b = random.Random(3), Builder()
    n, inner, outer = 12, .36, .50
    wall = [i for i in range(n) if i not in (2, 3)]   # l'ouverture regarde vers +Y
    for i in wall:
        a0, a1 = i / n * math.tau, (i + 1) / n * math.tau
        high = .92 + rng.uniform(-.07, .07)
        for z0, z1, w0, w1, mat in ((-DEEP * .6, .28, 1.18, 1.0, "tronc"), (.28, high, 1.0, .92, "tronc")):
            quad = lambda z, w: [Vector((math.cos(a) * r, math.sin(a) * r, z)) for a, r in ((a0, inner * .96), (a0, outer * w), (a1, outer * w), (a1, inner * .96))]
            verts = [b.bm.verts.new(p) for p in quad(z0, w0) + quad(z1, w1)]
            b.solid(verts, [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], lambda k: mat)
    cylinder(b, 0, 0, -.2, .30, .37, "coupe", segments=n)
    for k in range(6):   # les racines courent et replongent
        a = (k + .5) / 6 * math.tau + rng.uniform(-.2, .2)
        way = Vector((math.cos(a), math.sin(a), 0))
        mid, end = way * rng.uniform(.78, .92) + Vector((0, 0, .07)), way * rng.uniform(1.15, 1.45) + Vector((0, 0, -.30))
        rod(b, way * .40 + Vector((0, 0, .24)), mid, .14, .085, "tronc")
        rod(b, mid, end, .085, .03, "tronc")
    # Le chapeau, un peu de travers.
    tilt = Matrix.Rotation(math.radians(7), 3, "X")
    hat = Builder()
    for z0, z1, r0, r1, mat in ((0, .10, .80, .86, "chapeau_b"), (.10, .30, .86, .62, "chapeau"), (.30, .44, .62, .22, "chapeau"), (.44, .48, .22, .05, "chapeau")):
        cylinder(hat, 0, 0, z0, z1, r0, mat, segments=11, top_radius=r1)
    for a, r, z, s in ((.4, .60, .27, .10), (1.9, .52, .33, .08), (3.1, .64, .24, .11), (4.4, .48, .35, .09), (5.4, .66, .23, .08)):
        cylinder(hat, math.cos(a) * r, math.sin(a) * r, z - .05, z + .05, s, "toile_creme", segments=6, top_radius=s * .6)
    b.merge(hat.bm, lambda f: hat.materials[f.material_index], lambda co: tilt @ co + Vector((0, .02, .84)))
    hat.bm.free()
    bowl(b, 0, .14, .30, .17, .10, "bois")
    for x, y in ((-.05, .12), (.05, .17), (.01, .09)):
        cylinder(b, x, y, .35, .43, .035, "liege", segments=6, top_radius=.02)
    for x, y, h in ((-.62, .42, .17), (-.74, .30, .11), (.66, .38, .13)):   # deux ou trois petits, à côté
        cylinder(b, x, y, -.15, h, .035, "toile_creme", segments=6)
        cylinder(b, x, y, h - .01, h + .08, .10, "chapeau_b", segments=8, top_radius=.02)
    return b.finish("roots")


def lake():
    """La Dormeuse : un filet tendu entre deux perches tordues, ses flotteurs, et une pierre plate creusée où l'eau reste."""
    rng, b = random.Random(5), Builder()
    left = [Vector((-.95, 0, -DEEP)), Vector((-.98, 0, .6)), Vector((-.86, 0, 1.25)), Vector((-.62, 0, 1.72))]
    right = [Vector((.92, 0, -DEEP)), Vector((1.0, 0, .55)), Vector((.93, 0, 1.15)), Vector((.70, 0, 1.52))]
    for pole in (left, right):
        for k, (p, q) in enumerate(zip(pole, pole[1:])):
            rod(b, p, q, .07 - .012 * k, .058 - .012 * k, "bois")
    # La corde pend, le filet pend sous elle.
    cols, rows = 9, 5
    top = lambda t: left[3].lerp(right[3], t) + Vector((0, 0, -.10 - .52 * math.sin(t * math.pi)))
    knot = lambda c, r: top(c / cols) + Vector((math.sin(c * 1.3) * .015, .02 * math.sin(c + r), -.135 * r * (1 - .25 * abs(c / cols - .5))))
    for c in range(cols):
        rod(b, top(c / cols), top((c + 1) / cols), .016, .016, "corde", 5)
    for r in range(rows):
        for c in range(cols):
            rod(b, knot(c, r), knot(c + 1, r + 1), .0065, .0065, "filet", 3)
            rod(b, knot(c + 1, r), knot(c, r + 1), .0065, .0065, "filet", 3)
    for c in range(1, cols):
        p = top(c / cols)
        cylinder(b, p.x, p.y, p.z - .045, p.z + .045, .042, "liege" if c % 2 else "toile_creme", segments=7)
    # La pierre et son eau.
    add_rock(b, Vector((0, .48, -.05)), .52, rng, "roche", .62)
    cylinder(b, 0, .48, -.3, .31, .46, "roche", segments=9, top_radius=.36)
    bowl(b, 0, .48, .28, .30, .10, "roche_sombre", "eau_claire")
    for a, s in ((.6, .06), (2.4, .05), (4.0, .055)):   # des coquillages, comme on en rapporte
        x, y = math.cos(a) * .56, .55 + math.sin(a) * .34
        cylinder(b, x, y, -.02, .05, s, "toile_creme", segments=6, top_radius=s * .2)
    return b.finish("lake")


def stone():
    """Le Vieux Têtu : une dalle de travers sur deux blocs, une lanterne de mineur, un pic planté à côté."""
    rng, b = random.Random(9), Builder()
    for x, turn in ((-.52, .25), (.50, -.2)):
        cube = [Vector((sx * .22, sy * .32, 0)) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        rot = Matrix.Rotation(turn, 3, "Z")
        prism(b, [rot @ p + Vector((x, 0, -DEEP * .7)) for p in cube], Vector((0, 0, DEEP * .7 + (.62 if x < 0 else .56))), "roche_sombre")
    slab = [Vector((x, y, .615 - .05 * x)) for x, y in ((-1.02, -.36), (-.55, -.50), (.62, -.47), (1.0, -.22), (.94, .34), (.30, .50), (-.72, .46), (-1.06, .12))]
    prism(b, slab, Vector((0, 0, .19)), "roche")
    lantern(b, -.42, .04, .815, 1.0)
    # Les offrandes : du minerai, le plus beau devant.
    for x, y, s, mat in ((.10, .16, .085, "dorure"), (.30, .02, .10, "roche_sombre"), (.42, .22, .07, "caillou"), (.18, -.12, .075, "caillou")):
        add_rock(b, Vector((x, y, .80 - .05 * x)), s, rng, mat, .85)
    # Le pic : planté dans un éclat de roche, manche en l'air.
    add_rock(b, Vector((1.36, .22, .02)), .30, rng, "roche_sombre", .7)
    foot, grip = Vector((1.36, .22, .22)), Vector((1.62, .10, 1.12))
    rod(b, foot, grip, .032, .028, "bois")
    side = Vector((.42, .90, 0)).normalized()
    head = foot.lerp(grip, .10)
    rod(b, head, head + side * .34 + Vector((0, 0, -.17)), .050, .012, "metal", 5)
    rod(b, head, head - side * .32 + Vector((0, 0, -.12)), .050, .016, "metal", 5)
    return b.finish("stone")


def boot(b, x, y, z, turn, limp=0.0):
    """Une botte usée : semelle, pied, tige un peu affaissée."""
    rot = Matrix.Rotation(turn, 3, "Z")
    place = lambda p: rot @ Vector(p) + Vector((x, y, z))
    foot = [(-.055, -.10), (.055, -.10), (.065, .12), (.03, .20), (-.03, .20), (-.065, .12)]
    prism(b, [place((px * 1.12, py * 1.05, 0)) for px, py in foot], Vector((0, 0, .028)), "semelle")
    low, up = [place((px, py, .028)) for px, py in foot], [place((px * .85, py * .80 - .015, .115 if py < .1 else .085)) for px, py in foot]
    verts = [b.bm.verts.new(p) for p in low + up]
    b.solid(verts, [tuple(reversed(range(6))), tuple(range(6, 12))] + [(i, (i + 1) % 6, 6 + (i + 1) % 6, 6 + i) for i in range(6)], lambda k: "botte")
    ankle, knee = place((0, -.045, .09)), place((limp, -.055, .34))
    rod(b, ankle, knee, .062, .078, "botte", 7)
    rod(b, knee, knee + (knee - ankle).normalized() * .035, .088, .088, "corde", 7)
    rod(b, knee + (knee - ankle).normalized() * .030, knee + (knee - ankle).normalized() * .038, .066, .066, "creux", 7)


def road():
    """Sans-Semelle : une borne qui porte ses bottes, et celles que d'autres ont laissées."""
    rng, b = random.Random(13), Builder()
    n = 7
    ring = lambda r, z, dx=0.0: [Vector((dx + math.cos(i / n * math.tau + .2) * r, math.sin(i / n * math.tau + .2) * r * .8, z)) for i in range(n)]
    for (r0, z0, x0), (r1, z1, x1), mat in (((.42, -DEEP, 0), (.38, .35, 0), "roche"), ((.38, .35, 0), (.33, .92, .03), "roche"), ((.33, .92, .03), (.26, 1.02, .03), "caillou")):
        verts = [b.bm.verts.new(p) for p in ring(r0, z0, x0) + ring(r1, z1, x1)]
        b.solid(verts, [tuple(reversed(range(n))), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)], lambda k: mat)
    boot(b, -.07, -.03, 1.02, .16)
    boot(b, .14, -.02, 1.02, -.22, .03)
    boot(b, -.62, .30, .0, .9, -.05)
    boot(b, .60, .34, .0, -.5, .06)
    boot(b, .78, .16, .0, -.9)
    # Une poignée de sous, au pied de la borne.
    for k in range(6):
        a = rng.uniform(.25, 2.9)
        x, y = math.cos(a) * rng.uniform(.42, .56), math.sin(a) * rng.uniform(.42, .56)
        cylinder(b, x, y, .0, .022, .035, "dorure", segments=7)
    return b.finish("road")


def wind():
    """La Siffleuse : un fagot de roseaux creux, de tailles différentes, noués sur un pied de pierre. Le vent en joue."""
    rng, b = random.Random(17), Builder()
    add_rock(b, Vector((0, 0, .0)), .50, rng, "roche", .7)
    cylinder(b, 0, 0, -DEEP, .30, .36, "roche", segments=8, top_radius=.28)
    pipes = 9
    for i in range(pipes):
        t = i / (pipes - 1)
        a = math.radians(-160 + 320 * t)
        high = 1.0 + 1.25 * abs(math.sin(t * 2.6 + .35))
        foot = Vector((math.sin(a) * .15, -math.cos(a) * .15, .22))
        top = Vector((math.sin(a) * .34, -math.cos(a) * .34, high + .3))
        mat = "roseau" if i % 2 else "roseau_b"
        r = .062 - .014 * (high - 1)
        rod(b, foot, top, r, r * .92, mat, 7)
        way = (top - foot).normalized()
        rod(b, top + way * .001, top + way * .006, r * .68, r * .68, "creux", 7)
        for k in (.35, .68):   # les nœuds de la tige
            p = foot.lerp(top, k)
            rod(b, p - way * .012, p + way * .012, r * 1.18, r * 1.18, mat, 7)
    for z, r in ((.62, .245), (.70, .255), (1.08, .305)):   # la corde qui les tient
        n = 12
        for k in range(n):
            p, q = [Vector((math.cos(j / n * math.tau) * r, math.sin(j / n * math.tau) * r, z)) for j in (k, k + 1)]
            rod(b, p, q, .020, .020, "corde", 5)
    for side in (-1, 1):   # les deux bouts de la corde pendent, une plume au bout
        p = Vector((side * .09, .27, .64))
        q = Vector((side * .15, .31, .36))
        rod(b, p, q, .014, .012, "corde", 5)
        prism(b, [q + Vector((-.03, .0, .02)), q + Vector((0, .0, -.24)), q + Vector((.03, .0, .02))], Vector((0, .008, 0)), "toile_creme")
    return b.finish("wind")


def wedge(b, a0, a1, r0, r1, low, high, thick, mat):
    """Part de toit : un quartier de couronne qui monte du bord (low) vers le milieu (high)."""
    def corner(a, r, z):
        return b.bm.verts.new((math.cos(a) * r, math.sin(a) * r, z))
    v = [corner(a, r, z + d) for d in (0, thick) for a, r, z in ((a0, r1, low), (a1, r1, low), (a1, r0, high), (a0, r0, high))]
    b.solid(v, [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], lambda k: mat)


# Le sanctuaire, petit ou grand : la même coquille. R : rayon des murs ; low, high : hauteur du bord du toit au début et à
# la fin de la spirale ; eye : rayon de l'ouverture du milieu ; rise : pente du toit ; door : demi-ouverture de l'entrée.
SANCTUARIES = {
    "sanctuary": dict(R=4.3, low=2.7, high=4.5, eye=.95, rise=.95, blades=13, parts=16, rings=(2.45, 3.35), door=36, slab=.13, bowl=.55),
    "great_sanctuary": dict(R=9.7, low=5.4, high=10.6, eye=3.3, rise=2.1, blades=25, parts=30, rings=(5.2, 6.4, 7.6, 8.7), door=25, slab=.24, bowl=1.0),
}


def shell(R, low, high, eye, rise, blades, parts, rings, door, slab, bowl):
    """Murs et mobilier : des lames en spirale, un muret entre elles, des bancs en arc autour du feu. Entrée vers +Y."""
    rng, b = random.Random(21), Builder()
    feet = []
    big = R > 6
    start, sweep = math.radians(90 + door), math.radians(360 - 2 * door)
    edge = lambda a: low + (high - low) * ((a - math.pi / 2) % math.tau) / math.tau
    wide, thick = R * sweep / blades * .27, .16 if not big else .30
    for i in range(blades):
        a = start + sweep * i / (blades - 1)
        out, side = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0))
        z = edge(a) + (.55 if not big else 1.25)
        slope = wide * 1.1
        def ring(grow, bottom, top0, top1, half):
            return [out * (R + o * (thick + grow)) + side * s * (half + grow) + Vector((0, 0, h)) for h0, h1 in ((bottom, bottom), (top0, top1)) for s, o, h in ((-1, -1, h0), (1, -1, h1), (1, 1, h1), (-1, 1, h0))]
        def hexa(points, mat):
            b.solid([b.bm.verts.new(p) for p in points], [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], lambda k: mat)
        hexa(ring(0, -DEEP, z - slope, z, wide), "pierre_claire" if i % 3 else "pierre_claire_b")
        cap = ring(.03, 0, 0, 0, wide)
        for k, p in enumerate(cap):
            p.z = (z - slope if k % 4 in (0, 3) else z) + (.08 if k >= 4 else -.05)
        hexa(cap, "dorure")
        hexa(ring(.05, -DEEP, .30, .30, wide), "pierre_claire_b")
        feet.append((out.x * R, out.y * R, max(wide, .3)))
        if i + 1 < blades:   # le muret, et le vitrail bas de verre ambré au-dessus, une travée sur deux
            m = a + sweep / (blades - 1) / 2
            half = sweep / (blades - 1) / 2 - wide / R
            top = .85 if not big else 1.35
            for a0, a1, z0, z1, t, mat in ((m - half, m + half, -DEEP, top, thick * .8, "pierre_claire_b"), (m - half, m + half, top, top + .07, thick * 1.1, "pierre_claire")):
                quad = [Vector((math.cos(x) * r, math.sin(x) * r, z0)) for x, r in ((a0, R - t), (a0, R + t), (a1, R + t), (a1, R - t))]
                prism(b, quad, Vector((0, 0, z1 - z0)), mat)
            feet.append((math.cos(m) * R, math.sin(m) * R, max(half * R * .75, .3)))
    # Sol : des dalles en couronnes.
    r = eye + (.05 if not big else .2)
    while r < R - .3:
        r1 = min(r + (.85 if not big else 1.25), R - .2)
        n = max(9, int(r1 * 5 / (1 if not big else 1.6)))
        for k in range(n):
            a0, a1 = (k + .03 + r) / n * math.tau, (k + .97 + r) / n * math.tau
            quad = [Vector((math.cos(a) * q, math.sin(a) * q, -.5)) for a, q in ((a0, r + .02), (a0, r1 - .02), (a1, r1 - .02), (a1, r + .02))]
            prism(b, quad, Vector((0, 0, .53 + rng.uniform(0, .015))), "pierre_claire_b" if rng.random() < .35 else "pierre_claire")
        r = r1
    # Bancs : l'allée reste libre devant l'entrée.
    for j, r in enumerate(rings):
        gap = math.radians(door + 4) if not big else math.asin(min(.9, 1.6 / r))
        n = 5 if not big else 9
        span = (math.tau - 2 * gap) / n
        for k in range(n):
            a0, a1 = math.pi / 2 + gap + span * (k + .06), math.pi / 2 + gap + span * (k + .94)
            cuts = 3
            for c in range(cuts):
                p, q = a0 + (a1 - a0) * c / cuts, a0 + (a1 - a0) * (c + 1) / cuts
                quad = [Vector((math.cos(a) * w, math.sin(a) * w, .40)) for a, w in ((p, r - .17), (p, r + .17), (q, r + .17), (q, r - .17))]
                prism(b, quad, Vector((0, 0, .07)), "bois")
            for a in (a0 + .06, a1 - .06):
                x, y = math.cos(a) * r, math.sin(a) * r
                cylinder(b, x, y, 0, .41, .10, "pierre_claire_b", segments=6)
            for c in range(3 if not big else 4):
                a = a0 + (a1 - a0) * (c + .5) / (3 if not big else 4)
                feet.append((math.cos(a) * r, math.sin(a) * r, .24))
    if not big:
        cylinder(b, 0, 0, -DEEP, .14, .72, "pierre_claire_b", segments=12, top_radius=.68)
        cylinder(b, 0, 0, .14, .74, .26, "pierre_claire", segments=8, top_radius=.17)
        decor_bowl(b, 0, 0, .72, bowl, .30)
        feet.append((0, 0, .75))
    return b, feet


def decor_bowl(b, x, y, z, radius, height):
    bowl(b, x, y, z, radius, height, "dorure", "lueur")


def canopy(R, low, high, eye, rise, blades, parts, rings, door, slab, bowl):
    """Le toit : des plaques qui se chevauchent en montant autour du feu, et à la fin du tour, une haute fente de verre ambré.
    À part : le jeu l'efface quand le héros est dessous."""
    b = Builder()
    big = R > 6
    out = R + (.55 if not big else 1.1)
    for i in range(parts):
        a0, a1 = math.pi / 2 + math.tau * i / parts, math.pi / 2 + math.tau * (i + 1) / parts
        z = low + (high - low) * i / (parts - 1)
        wedge(b, a0 - .01, a1 + .035, eye, out, z, z + rise, slab, "toit_miel" if i % 3 else "toit_miel_b")
        wedge(b, a0 - .012, a1 + .037, out - .02, out + .09, z - .05, z - .05, slab + .09, "dorure")
        wedge(b, a0 - .012, a1 + .037, eye - .08, eye + .02, z + rise - .04, z + rise - .04, slab + .09, "dorure")
    # La fente : du bord bas au bord haut de la spirale, juste au-dessus de l'entrée.
    face = lambda x, y0, y1: [Vector((x, y, z)) for y, z in ((y0[0], y0[1]), (y1[0], y1[1]), (y1[0], y1[2]), (y0[0], y0[2]))]
    t = .05 if not big else .09
    panes = 4 if not big else 7
    for k in range(panes):
        f0, f1 = (k + .06) / panes, (k + .94) / panes
        at = lambda f: (eye + (out - .25 - eye) * f, low + rise * (1 - f) + slab, high + rise * (1 - f))
        prism(b, face(-t, at(f0), at(f1)), Vector((2 * t, 0, 0)), "lueur")
    for k in range(panes + 1):
        y = eye + (out - .25 - eye) * k / panes
        lift = rise * (1 - k / panes)
        box(b, -t * 1.6, y - t, low + lift, t * 1.6, y + t, high + lift + slab, "dorure")
    return b


def loft(b, rings, mat, n=14):
    """Peau entre des anneaux (x, y, z, rx, ry, plis, rotation)."""
    verts = []
    for x, y, z, rx, ry, fold, turn in rings:
        for i in range(n):
            a = i / n * math.tau + turn
            k = 1 + (fold if i % 2 else -fold)
            verts.append(b.bm.verts.new((x + math.cos(a) * rx * k, y + math.sin(a) * ry * k, z)))
    m = len(rings)
    faces = [tuple(reversed(range(n))), tuple(range((m - 1) * n, m * n))]
    faces += [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for j in range(m - 1) for i in range(n)]
    b.solid(verts, faces, lambda k: mat)


def great_statue():
    """Élumine : debout, elle abrite une flamme du vent avec la main. Environ 19 m, socle compris ; sa tête et sa flamme
    dépassent du toit. Ni voile, ni couronne, ni bras levé : une femme qui veille."""
    f = Builder()
    # Le corps est dessiné à l'échelle 1 = 1 tête (huit têtes de haut), tourné vers +Y, puis agrandi.
    loft(f, [(0, 0, 0, 1.14, 1.02, .10, 0), (0, -.02, .9, 1.02, .90, .11, .08), (0, -.03, 2.2, .88, .74, .10, .18), (0, -.02, 3.5, .78, .62, .07, .28),
             (0, 0, 4.35, .66, .50, .03, .34), (0, .02, 4.9, .56, .43, .0, .36), (0, .03, 5.6, .68, .48, .0, .38), (0, 0, 6.15, .78, .44, .0, .40), (0, -.02, 6.45, .62, .38, .0, .42), (0, 0, 6.66, .28, .26, .0, .44)], "pierre_claire")
    # Une ceinture, et le long manteau qui s'enroule autour d'elle en montant, comme les lames.
    loft(f, [(0, .02, 4.84, .60, .46, 0, .36), (0, .02, 5.00, .60, .46, 0, .36)], "dorure")
    turns = 30
    for i in range(turns):
        t0, t1 = i / turns, (i + 1.06) / turns
        def spot(t, share):
            a = math.radians(285 - 400 * t)
            r = 1.36 - .62 * t
            z = .05 + 5.55 * t + share * (1.35 - .50 * t)
            k = 1 - .13 * share
            return Vector((math.cos(a) * r * k, math.sin(a) * r * .84 * k, z))
        corners = [spot(t0, 0), spot(t1, 0), spot(t1, 1), spot(t0, 1)]
        def slab(points, grow, mat):
            inward = [Vector((-p.x, -p.y, 0)).normalized() * .11 for p in points]
            verts = [f.bm.verts.new(p - w * grow) for p, w in zip(points, inward)] + [f.bm.verts.new(p + w * (1 + grow)) for p, w in zip(points, inward)]
            f.solid(verts, [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)], lambda k: mat)
        slab(corners, 0, "pierre_claire_b")
        slab([corners[0], corners[1], corners[1].lerp(corners[2], .10), corners[0].lerp(corners[3], .10)], .25, "dorure")
    # Le col du manteau, retombé sur les épaules.
    loft(f, [(0, -.04, 6.02, .98, .62, .04, .2), (0, -.05, 6.34, .84, .54, .04, .2), (0, -.06, 6.60, .46, .40, .0, .2), (0, -.05, 6.66, .32, .30, 0, .2)], "pierre_claire_b", 12)
    rod(f, Vector((0, -.02, 6.5)), Vector((0, .05, 7.0)), .185, .170, "peau_pierre", 9)
    # Tête : penchée vers la flamme.
    tilt = Matrix.Rotation(math.radians(-14), 3, "X")
    head = Builder()
    loft(head, [(0, .05, -.44, .13, .12, 0, 0), (0, .05, -.32, .25, .26, 0, 0), (0, .02, -.08, .33, .36, 0, 0), (0, -.01, .16, .35, .39, 0, 0), (0, -.03, .36, .29, .33, 0, 0), (0, -.04, .47, .12, .15, 0, 0)], "peau_pierre", 10)
    prism(head, [Vector((-.035, .36, .05)), Vector((.035, .36, .05)), Vector((.05, .37, -.13)), Vector((-.05, .37, -.13))], Vector((0, .07, -.015)), "peau_pierre")
    for s in (-1, 1):   # paupières baissées, sourcils
        prism(head, [Vector((s * .07, .345, .015)), Vector((s * .22, .295, .015)), Vector((s * .21, .305, -.03)), Vector((s * .08, .355, -.03))], Vector((0, .025, 0)), "pierre_claire_b")
        prism(head, [Vector((s * .05, .36, .09)), Vector((s * .24, .29, .10)), Vector((s * .24, .29, .125)), Vector((s * .05, .36, .12))], Vector((0, .03, 0)), "pierre_claire_b")
    prism(head, [Vector((-.08, .325, -.235)), Vector((.08, .325, -.235)), Vector((.06, .325, -.265)), Vector((-.06, .325, -.265))], Vector((0, .03, 0)), "pierre_claire_b")
    # Cheveux mi-longs : une calotte, puis trois grandes mèches que le vent couche du même côté.
    loft(head, [(0, -.16, -.24, .27, .24, .0, .1), (0, -.10, .08, .385, .37, .0, .2), (0, -.05, .32, .37, .385, .0, .3), (.02, -.05, .49, .22, .25, .0, .4), (.03, -.05, .54, .07, .08, 0, .4)], "dorure", 10)
    for y, z, size, bend in ((-.12, .16, .25, .10), (-.20, -.06, .23, .0), (-.24, -.26, .19, -.10)):
        way = [Vector((.02, y - .10, z - .06)), Vector((.44, y - .08, z - .02)), Vector((.78, y - .20, z + bend * .5)), Vector((1.16, y - .24, z + bend * 1.6))]
        for (p, q), (r0, r1) in zip(zip(way, way[1:]), ((size, size * .86), (size * .86, size * .52), (size * .52, .02))):
            rod(head, p - (q - p) * (.18 if p != way[0] else 0), q, r0, r1, "dorure", 7)
    f.merge(head.bm, lambda g: head.materials[g.material_index], lambda co: tilt @ (co * 1.10) + Vector((0, .10, 7.38)))
    head.bm.free()
    # Bras gauche : il porte la coupe, devant la poitrine. Bras droit : la main ouverte la garde du vent.
    cup = Vector((-.12, 1.12, 5.55))
    for shoulder, elbow, wrist in ((Vector((-.72, .02, 6.16)), Vector((-.98, .46, 5.24)), cup + Vector((-.16, -.16, -.22))), (Vector((.72, .02, 6.16)), Vector((1.06, .56, 5.50)), Vector((.52, 1.10, 5.92)))):
        rod(f, shoulder, elbow, .25, .24, "pierre_claire", 8)
        rod(f, elbow, elbow.lerp(wrist, .62), .25, .30, "pierre_claire", 8)
        rod(f, elbow.lerp(wrist, .50), wrist, .11, .085, "peau_pierre", 7)
    for a in range(4):   # la paume sous la coupe
        t = math.radians(200 + 48 * a)
        rod(f, cup + Vector((-.10, -.10, -.20)), cup + Vector((math.cos(t) * .20, math.sin(t) * .20, -.04)), .055, .035, "peau_pierre", 5)
    bowl(f, cup.x, cup.y, cup.z - .10, .34, .20, "dorure", "lueur")
    for r0, r1, z0, z1, mat in ((.13, .20, .02, .18, "lueur"), (.20, .13, .18, .42, "lueur"), (.13, .01, .42, .78, "lueur")):
        cylinder(f, cup.x, cup.y, cup.z + z0, cup.z + z1, r0, mat, segments=6, top_radius=r1)
    palm = Vector((.50, 1.12, 5.95))   # dressée, doigts joints, courbée autour de la flamme
    prism(f, [palm + Vector((-.02, -.14, -.12)), palm + Vector((-.02, .15, -.10)), palm + Vector((-.06, .16, .16)), palm + Vector((-.06, -.13, .16))], Vector((.075, 0, 0)), "peau_pierre")
    for k in range(4):
        y = -.095 + .075 * k
        rod(f, palm + Vector((-.02, y, .14)), palm + Vector((-.09, y, .36 + .05 * (1 - abs(k - 1.5) / 1.5))), .040, .026, "peau_pierre", 5)
    rod(f, palm + Vector((-.02, -.14, -.02)), palm + Vector((-.12, -.24, .16)), .042, .026, "peau_pierre", 5)
    b = Builder()
    for z0, z1, r0, r1, mat in ((-DEEP, .45, 3.25, 3.2, "pierre_claire_b"), (.45, .95, 3.05, 3.0, "pierre_claire"), (.95, 1.45, 2.92, 2.88, "pierre_claire_b")):
        cylinder(b, 0, 0, z0, z1, r0, mat, segments=16, top_radius=r1)
    cylinder(b, 0, 0, 1.45, 3.2, 2.75, "pierre_claire", segments=12, top_radius=2.65)
    for z in (1.50, 3.05):
        cylinder(b, 0, 0, z, z + .16, 2.82, "dorure", segments=12)
    size = 1.95
    b.merge(f.bm, lambda g: f.materials[g.material_index], lambda co: co * size + Vector((0, -.15, 3.2)))
    f.bm.free()
    return b.finish("great_statue")


def main():
    wanted = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    for make in (spire, roots, lake, stone, road, wind, great_statue):
        if not wanted or make.__name__ in wanted:
            decor.clear_scene()
            decor.export(make(), os.path.join(OUT, make.__name__ + ".glb"))
    feet = {}
    for name, sizes in SANCTUARIES.items():
        decor.clear_scene()
        walls, feet[name] = shell(**sizes)
        if wanted and name not in wanted:
            continue
        decor.export(walls.finish(name), os.path.join(OUT, name + ".glb"))
        decor.clear_scene()
        decor.export(canopy(**sizes).finish(name + "_roof"), os.path.join(OUT, name + "_roof.glb"))
    # La scène à poser dans un village : murs, toit à part, statue, et où l'on ne passe pas.
    for name, spots in feet.items():
        big = name.startswith("great")
        if big:
            spots.append((0, 0, 3.1))
        parts = [("Walls", name), ("Roof", name + "_roof")] + ([("Statue", "great_statue")] if big else [])
        text = ["[gd_scene format=3]", ""] + [f'[ext_resource type="PackedScene" path="res://Assets/Models/Generated/cults/{model}.glb" id="{part}"]' for part, model in parts]
        numbers = ", ".join(f"{x:.2f}, 0, {-y:.2f}, {r:.2f}" for x, y, r in spots)
        text += ["", f'[node name="{"GreatSanctuary" if big else "Sanctuary"}" type="Node3D" groups=["obstacle_feet"]]', f"metadata/feet = PackedFloat32Array({numbers})", ""]
        for part, _ in parts:
            text += [f'[node name="{part}" parent="."{" groups=[\"canopy\"]" if part == "Roof" else ""} instance=ExtResource("{part}")]'] + ([f"metadata/radius = {SANCTUARIES[name]['R'] + .8:.1f}"] if part == "Roof" else []) + [""]
        path = os.path.join(OUT, "..", "..", "..", "..", "Scenes", "Town", "Parts", name + ".tscn")
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8", newline="\n") as out:
            out.write("\n".join(text))


if __name__ == "__main__":
    main()
