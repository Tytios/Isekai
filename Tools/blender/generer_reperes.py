"""Grands repères du paysage (un par région), à l'échelle réelle : 1 unité = 1 m, visibles à deux cents mètres.

    blender -b -P Tools/blender/generer_reperes.py [-- dossier]

Silhouettes franches et peu de facettes : on les voit surtout de loin. Aucun signe, aucune inscription.
Chacun a son parcours jusqu'au sommet (parcours.py), écrit aussi dans Data/Climbs pour le jeu.
"""
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(__file__))
import generer_decor as decor  # noqa: E402
from parcours import BVHTree, Course, column  # noqa: E402
from generer_decor import Builder, add_limb, add_rock, clear_scene, cylinder, export, prism  # noqa: E402


def blob(b, center, size, rng, top, under, detail=2, rough=.14, cut=.55):
    """Masse à grands pans : houppier ou rocher selon les matières."""
    ico = bmesh.new()
    bmesh.ops.create_icosphere(ico, subdivisions=detail, radius=1.0)
    for v in ico.verts:
        v.co *= rng.uniform(1 - rough, 1 + rough)
    b.merge(ico, lambda f: top if f.normal.z > cut else under, lambda co: Vector(center) + Vector((co.x * size[0], co.y * size[1], co.z * size[2])))
    ico.free()


def skin(b):
    """La surface déjà bâtie, pour y accrocher les prises."""
    return BVHTree.FromBMesh(b.bm)


def done(b, course, seed, name, chest, reward):
    course.relax(skin(b))
    course.draw(b, skin(b), seed)
    obj = b.finish(name)
    obj["sound"] = course.check(obj, name)
    course.write(os.path.join(os.path.dirname(__file__), "..", "..", "Data", "Climbs", name + ".tres"), chest, reward)
    return obj


def giant_tree():
    """Arbre géant : tronc vrillé sur d'énormes racines, houppiers étagés, 28 m. On le grimpe par ses champignons, puis par une branche morte, jusqu'au nid."""
    rng, b = random.Random(71), Builder()
    path = [Vector((0, 0, -.6)), Vector((.3, -.2, 3.2)), Vector((-.5, .4, 7.5)), Vector((.4, .7, 12)), Vector((.1, .1, 16))]
    for (p, q), (r0, r1) in zip(zip(path, path[1:]), ((2.5, 1.75), (1.75, 1.5), (1.5, 1.25), (1.25, .8))):
        add_limb(b, p, q, r0, r1, 9)
    for k in range(9):
        a = k / 9 * math.tau + rng.uniform(-.2, .2)
        out = Vector((math.cos(a), math.sin(a), 0))
        reach = rng.uniform(4.2, 6.6)
        add_limb(b, out * 1.1 + Vector((0, 0, 2.6)), out * reach * .55 + Vector((0, 0, .75)), .85, .55, 6)
        add_limb(b, out * reach * .55 + Vector((0, 0, .75)), out * reach + Vector((0, 0, -.5)), .55, .18, 6)
    crowns = [((0, 0, 23), (6.6, 6.2, 4.6), 2)]
    for k in range(8):
        a = k / 8 * math.tau + rng.uniform(-.25, .25)
        if k == 0:
            continue  # la place de la branche morte
        a += {1: .22, 7: -.22}.get(k, 0)
        start = path[2].lerp(path[4], .25 + .7 * (k % 3 if k != 6 else 1) / 2)
        far = rng.uniform(6.5, 9.5)
        end = Vector((math.cos(a) * far, math.sin(a) * far, start.z + rng.uniform(2.5, 6)))
        add_limb(b, start, end, .62, .22, 6)
        s = rng.uniform(3.3, 4.7) if k not in (1, 7) else 3.2
        crowns.append((tuple(end + Vector((0, 0, .8))), (s, s * rng.uniform(.85, 1.1), s * .62), 2))
    for center, size, detail in crowns:
        blob(b, center, size, rng, "feuillu_clair", "feuillu", detail)
    for k in range(7):  # lianes
        a = rng.uniform(0, math.tau)
        top = Vector((math.cos(a) * rng.uniform(5, 8), math.sin(a) * rng.uniform(5, 8), rng.uniform(12, 15)))
        add_limb(b, top + Vector((0, 0, 3)), top - Vector((rng.uniform(-.3, .3), 0, rng.uniform(1, 4))), .07, .04, 3)
    # Une liane géante part du tronc, longe les houppiers et se couche sur le plus haut.
    bough = [Vector((.4, .6, 8.2)), Vector((4.4, .2, 9.4)), Vector((7.2, 0, 11.0)), Vector((9.4, .2, 13.6)), Vector((10.7, -.2, 17)), Vector((11.0, .2, 20.4)),
             Vector((10.3, 0, 23.6)), Vector((8.2, .1, 26.2))]
    thick = [.95, .78, .68, .60, .53, .47, .41, .36]
    for (p, q), (r0, r1) in zip(zip(bough, bough[1:]), zip(thick, thick[1:])):
        add_limb(b, p, q, r0, r1, 7)
    arm = [bough[-1], Vector((5.2, 0, 27.2)), Vector((3.0, .2, 27.9)), Vector((1.0, .2, 27.9))]
    for (p, q), (r0, r1) in zip(zip(arm, arm[1:]), ((.36, .32), (.32, .27), (.27, .2))):
        add_limb(b, p, q, r0, r1, 6)
    along = []
    for (p, q), (r0, r1) in zip(zip(bough[1:], bough[2:]), zip(thick[1:], thick[2:])):
        n = max(2, math.ceil((q - p).length / .7))
        along += [(p.lerp(q, k / n), (r0 + (r1 - r0) * k / n) * 1.05, .5) for k in range(n + 1)]
    leaves = [(Vector(c) + Vector((0, 0, k / 4 * s[2])), max(s[0], s[1]) * math.sqrt(1 - (k / 4.3) ** 2), s[2] / 8) for c, s, _ in crowns for k in range(-4, 5)]
    c = Course(column(path, [2.6, 1.8, 1.55, 1.3, .9], -1, 16) + along + leaves)
    p, h = c.hug((-5.4, -2.6, 1.0), -.9, 9.6, step=2.3, room=1.05, kind="shelf", stop=lambda q: q.z > 7.5 and q.x > 2.2 and q.y < 0)
    TREE(c, p, along)
    c.drums = [d for d in c.drums if d not in leaves]  # le feuillage cède sous l'épaule, il n'arrête personne
    return done(b, c, 71, "landmark_tree", Vector((.1, .2, 28.45)), ((("antler_pendant", 1), ("heartwood", 2)), 40))


def leaning_tower():
    """Tour de guet qui penche, éventrée en haut, 21 m."""
    rng, b = random.Random(72), Builder()
    lean = Matrix.Rotation(math.radians(9), 3, "Y")
    count, rows = 14, 24
    for k in range(rows):
        z, r = k * .88 - 1.2, 3.5 - k * .038
        flare = .45 if k >= rows - 5 else 0
        for i in range(count):
            shift = .5 * (k % 2)
            a0, a1 = (i + shift) / count * math.tau + .012, (i + 1 + shift) / count * math.tau - .012
            middle = (a0 + a1) / 2
            # La brèche : le sommet manque d'un côté, plus haut de l'autre.
            if k > rows - 8 + 7 * (.5 + .5 * math.cos(middle - 2.4)) + rng.uniform(-.8, .8):
                continue
            if k in (2, 3, 4) and abs(math.sin(middle / 2 - .4)) < .13:
                continue  # la porte
            if k in (11, 12, 16, 17) and i % 5 == (1 if k < 14 else 3):
                continue  # les fentes
            r1 = r + flare + rng.uniform(-.05, .05)
            poly = [lean @ Vector((math.cos(a) * q, math.sin(a) * q, z)) for a, q in ((a0, r - .7), (a0, r1), (a1, r1), (a1, r - .7))]
            prism(b, poly, lean @ Vector((0, 0, .84)), "pierre" if rng.random() < .68 else "pierre_sombre")
    for k in range(5):  # poutres nues du dernier étage
        y = -2 + k
        add_limb(b, lean @ Vector((-3.2, y, 15.2)), lean @ Vector((3.4 - rng.uniform(0, 2), y, 15.2)), .16, .14, 4)
    for _ in range(16):
        a, d = rng.uniform(1.6, 3.6), rng.uniform(4.2, 8.0)
        s = rng.uniform(.5, 1.3)
        add_rock(b, Vector((math.cos(a) * d, math.sin(a) * d, s * .1)), s, rng, "pierre" if rng.random() < .5 else "pierre_sombre", .7)
    drums = [(lean @ Vector((0, 0, k * .88 - .76)), 3.56 - k * .038 + (.3 if k >= rows - 5 else 0), .5) for k in range(rows)]
    c = Course(drums)
    c.hug((lean @ Vector((math.cos(4.7) * 4.7, math.sin(4.7) * 4.7, 1.0))), .1, 20.4, kind="deck")
    p, r, _, k = c.ledges.pop()
    inward = lean @ Vector((0, 0, p.z)) - p
    c.add(p.x + inward.x * .12, p.y + inward.y * .12, 20.4, 1.9, True, "deck")
    top = c.ledges[-1][0]
    return done(b, c, 72, "landmark_tower", top - Vector((inward.x, inward.y, 0)).normalized() * .95, ((("mana_crystal", 1), ("moonstone", 2)), 60))


def TREE(c, p, along):
    """Du tronc à la branche morte, autour d'elle, puis sur le bras qui mène au nid."""
    c.hug(p, -.3, 24.8, step=2.2, r=.78, room=.98, turn=1, kind="shelf", along=along)
    c.ledges[9][0].y -= .3  # au passage du tronc à la liane, un rien plus au large
    c.ledges[10][0].y -= .7
    LAST(c)


def LAST(c):
    q = c.ledges[-1][0]
    # Le dernier détour, autour de la liane : ni sur la prise d'avant, ni trop loin de la suivante.
    ring = [Vector((8.7 + math.cos(k / 24 * math.tau) * 1.45, math.sin(k / 24 * math.tau) * 1.45, 25.85)) for k in range(24)]
    n = min(ring, key=lambda v: abs((v - q).xy.length - 2.2) + abs((v - Vector((6.6, 0, 0))).xy.length - 2.35) * 2)
    c.add(n.x, n.y, 25.85, .8, False, "shelf")
    c.add(6.6, 0, 26.95, .8, False, "shelf")
    c.add(4.5, .1, 27.9, .8, False, "shelf")
    c.add(1.2, .2, 28.45, 1.9, True, "nest")


def ARCH(c):
    """Autour de la pile jusqu'à l'épaule de l'arche, puis sur son dos."""
    c.hug((-14.4, -1.6, 1.0), -1.2, 10.0, room=1.25, turn=1, stop=lambda q: q.z > 7.4 and q.x < -9.5)
    for k, a in enumerate((.49, .575, .66, .745, .835, .93, 1.03, 1.14, 1.27)):
        x, z = -math.cos(a) * 9.5, math.sin(a) * 15 - 1
        c.add(x - .3, 0 if k > 7 else .95 - 1.9 * (k % 2), z + (3.9 - 1.9 * math.sin(a)) * .97, .85)
    c.add(0, 0, 16.2, 1.9, True)


def stone_arch():
    """Arche de roche naturelle, 15 m sous la clé, assez large pour passer dessous."""
    rng, b = random.Random(73), Builder()
    steps = 15
    for i in range(steps + 1):
        t = i / steps
        a = math.pi * t
        x, z = -math.cos(a) * 9.5, math.sin(a) * 15 - 1.0
        thick = 3.9 - 1.9 * math.sin(a)
        blob(b, (x, rng.uniform(-.5, .5), z), (thick, thick * .92, thick * .85), rng, "mousse" if t > .2 and t < .8 else "roche", "roche" if i % 3 else "roche_sombre", 1, .16, .72)
    for side in (-1, 1):
        for _ in range(5):
            s = rng.uniform(1.0, 2.2)
            add_rock(b, Vector((side * rng.uniform(9, 14), rng.uniform(-5, 5), s * .1)), s, rng, "roche_sombre" if rng.random() < .5 else "roche", .7)
    drums = []
    for i in range(steps + 1):
        a = math.pi * i / steps
        thick = 3.9 - 1.9 * math.sin(a)
        for k in range(-4, 5):
            share = 1 - (k / 4.6) ** 2
            drums.append((Vector((-math.cos(a) * 9.5, 0, math.sin(a) * 15 - 1 + k * thick * .2)), thick * 1.02 * math.sqrt(share), thick * .11))
    c = Course(drums)
    ARCH(c)
    top = c.ledges[-1][0]
    return done(b, c, 73, "landmark_arch", top + Vector((.95, 0, 0)), ((("mana_crystal", 2), ("heartwood", 4)), 120))


def needle():
    """Aiguille de pierre penchée, veinée de cristal, 26 m."""
    rng, b = random.Random(74), Builder()
    def spire(x, y, height, radius, tilt):
        rings, sides = 7, 7
        turn = rng.uniform(0, 1)
        ring = []
        for k in range(rings):
            t = k / (rings - 1)
            r = radius * (1 - t) ** .75 * rng.uniform(.88, 1.1) + .05
            c = Vector((x + tilt[0] * t * height, y + tilt[1] * t * height, t * height - 1.0))
            ring.append([c + Vector((math.cos(turn + j / sides * math.tau) * r * rng.uniform(.88, 1.12), math.sin(turn + j / sides * math.tau) * r * rng.uniform(.88, 1.12), rng.uniform(-.4, .4) if 0 < k < rings - 1 else 0)) for j in range(sides)])
        for k in range(rings - 1):
            for j in range(sides):
                n = (j + 1) % sides
                b.face([ring[k][j], ring[k][n], ring[k + 1][n], ring[k + 1][j]], "roche_sombre" if (j + k) % 3 == 0 else "roche")
        b.face(ring[-1], "roche")
    spire(0, 0, 27, 4.4, (.10, .03))
    spire(5.2, 2.0, 13, 2.6, (.16, .05))
    spire(-3.8, 3.4, 9, 2.2, (-.12, .08))
    spire(1.5, -5.0, 6, 1.7, (.05, -.16))
    for x, y, h, tilt in ((3.4, -2.6, 3.4, (.9, -.7)), (4.3, -1.5, 2.3, (1.0, -.2)), (-3.6, -2.0, 2.8, (-.9, -.6)), (2.4, -3.8, 1.9, (.3, -.8))):
        decor.crystal(b, x, y, -.3, .42, h, tilt)
    drums = []
    for x, y, height, radius, tilt in ((0, 0, 27, 4.4, (.10, .03)), (5.2, 2.0, 13, 2.6, (.16, .05)), (-3.8, 3.4, 9, 2.2, (-.12, .08)), (1.5, -5.0, 6, 1.7, (.05, -.16))):
        for k in range(height):
            t = (k + .5) / height
            drums.append((Vector((x + tilt[0] * t * height, y + tilt[1] * t * height, t * height - 1)), radius * (1 - t) ** .75 * 1.1 + .1, .5))
    drums += [(Vector((x, y, .8)), 1.5, 1.2) for x, y in ((4.0, -3.0), (-4.4, -2.6), (2.8, -4.6))]
    c = Course(drums)
    c.hug((-5.9, -.6, 1.0), 1.9, 23.6, room=1.15, turn=-1)
    p, r, _, k = c.ledges.pop()
    ahead = (p - c.ledges[-1][0]).xy.normalized() * .7  # plus large, donc plus loin : on n'arrive pas dessous
    c.add(p.x + ahead.x, p.y + ahead.y, p.z, 1.6, True, k)
    c_top = c.ledges[-1][0]
    out = Vector((c_top.x - 2.4, c_top.y - .7, 0)).normalized()
    return done(b, c, 74, "landmark_needle", c_top + out * .85, ((("moonstone", 4), ("moon_charm", 1)), 90))


def giant_stones():
    """Cercle de dalles levées, l'une d'elles tombée ; 11 m."""
    rng, b = random.Random(75), Builder()
    count = 7
    for i in range(count):
        a = i / count * math.tau
        spin = Matrix.Rotation(a, 3, "Z")
        # Un escalier de géant : chaque dalle dépasse la précédente, à partir de celle qui est tombée.
        h, w, d = (7.6, 9.2, 10.8, 12.4, 9, 4.2, 6.0)[i], rng.uniform(1.35, 1.6), rng.uniform(.75, .85)
        lie = Matrix.Rotation(math.radians(94 if i == 4 else rng.uniform(-3, 3)), 3, "Y")
        lift = 1.1 if i == 4 else -1.0
        shape = [(-d, -w), (d, -w * .9), (d * .9, w), (-d, w * .85)]
        low = [Vector((x, y, 0)) for x, y in shape]
        high = [Vector((x * .75, y * .78, h + (.9 if j < 2 and i == 4 else 0))) for j, (x, y) in enumerate(shape)]
        at = lambda p: spin @ (lie @ p + Vector((9.0, 0, lift)))
        low, high = [at(p) for p in low], [at(p) for p in high]
        for j in range(4):
            n = (j + 1) % 4
            b.face([low[j], low[n], high[n], high[j]], "roche" if j % 2 else "roche_sombre")
        b.face(high, "mousse")
        b.face(low[::-1], "roche_sombre")
    cylinder(b, 0, 0, -.8, .45, 3.0, "pierre_sombre", segments=9, top_radius=2.7)
    for _ in range(10):
        a, d = rng.uniform(0, math.tau), rng.uniform(4, 12)
        s = rng.uniform(.4, .9)
        add_rock(b, Vector((math.cos(a) * d, math.sin(a) * d, s * .1)), s, rng, "roche", .7)
    drums, c = [], Course([])
    ring = lambda a, z, far=9.0: Vector((math.cos(a) * far, math.sin(a) * far, z))
    unit = math.tau / count
    c.add(*ring(4.32 * unit, 1.1), .8, False, "post")
    c.add(*ring(4.64 * unit, 2.2, 9.6), .8, False, "post")
    for n, i in enumerate((5, 6, 0, 1, 2, 3)):
        top = (4.2, 6.0, 7.6, 9.2, 10.8, 12.4)[n] - 1.0
        last = n == 5
        c.add(*ring(i * unit, top + .12), 1.9 if last else 1.15, True, "cap")
        if not last:
            for s, far in ((.34, 9.7), (.67, 8.6)):
                c.add(*ring((i + s) * unit, top + .12 + 1.6 * s), .72, False, "post")
    for p, r, rest, kind in c.ledges:
        z = -1.0
        while z < p.z - .55:
            drums.append((Vector((p.x, p.y, z + .5)), r * 1.06 if kind == "post" else 1.35, .5))
            z += 1
    c.drums = drums
    top = c.ledges[-1][0]
    return done(b, c, 75, "landmark_stones", ring(3 * unit, top.z, 9.95), ((("frost_crystal", 1), ("moonstone", 3)), 150))


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    out = argv[0] if argv else os.path.join(os.path.dirname(__file__), "..", "..", "Assets", "Models", "Generated", "landmarks")
    os.makedirs(out, exist_ok=True)
    only = argv[2] if len(argv) > 2 else ""
    for build in (b for b in (giant_tree, leaning_tower, stone_arch, needle, giant_stones) if only in b.__name__):
        clear_scene()
        obj = build()
        if not obj.get("sound", True) and len(argv) < 2:
            raise SystemExit(f"{obj.name} : parcours impossible, rien n'est exporté.")
        print("REPERE", obj.name, len(obj.data.polygons), [round(v, 1) for v in obj.dimensions])
        export(obj, os.path.join(out, obj.name.split(".")[0] + ".glb"))
        if len(argv) > 1:
            shoot(obj, os.path.join(argv[1], obj.name.split(".")[0] + ".png"))


def shoot(obj, path):
    """Image de contrôle."""
    scene = bpy.context.scene
    size = max(obj.dimensions)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(cam)
    cam.location = Vector((size * .9, -size * 1.5, size * .55))
    cam.rotation_euler = (Vector((0, 0, obj.dimensions.z * .42)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    cam.data.clip_end = 500
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    scene.collection.objects.link(sun)
    sun.data.energy, sun.rotation_euler = 4, (math.radians(50), 0, math.radians(35))
    scene.world = scene.world or bpy.data.worlds.new("w")
    scene.world.use_nodes = True
    scene.world.node_tree.nodes["Background"].inputs[0].default_value = (.4, .55, .75, 1)
    scene.camera, scene.render.resolution_x, scene.render.resolution_y = cam, 480, 480
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light, scene.display.shading.color_type, scene.display.shading.show_shadows = "STUDIO", "MATERIAL", True
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    main()
