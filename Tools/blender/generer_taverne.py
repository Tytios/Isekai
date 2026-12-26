"""Décor des tavernes (notes de conception §10.5.1) : trophées, cadres, râteliers, tonneaux… Le jeu en tire
au sort une partie pour chaque salle, d'après sa graine.

1 unité = 1 m, Z en haut. Deux familles :
  - au mur (`wall_*`, `trophy_*`) : le dos est en Y = 0, l'objet avance vers −Y, son milieu est à l'origine ;
  - au sol (`floor_*`) : posé à Z = 0, le dos au mur en Y = 0, l'objet avance vers −Y.

Usage : blender -b -P generer_taverne.py -- [noms…]
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bmesh  # noqa: E402
import bpy  # noqa: E402
import generer_decor as decor  # noqa: E402
import generer_hall as hall  # noqa: E402  (complète la palette)
from generer_decor import Builder, box, cylinder, prism  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

GENERATED = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Models", "Generated")
decor.PALETTE.update({
    "ail": ((0.500, 0.450, 0.360), 1.0), "piment": ((0.330, 0.045, 0.025), 0.7), "filet": ((0.190, 0.165, 0.110), 1.0),
    "laine_bleue": ((0.045, 0.070, 0.150), 1.0), "laine_verte": ((0.050, 0.095, 0.060), 1.0), "laine_ocre": ((0.330, 0.190, 0.060), 1.0),
    "cuivre": ((0.420, 0.170, 0.075), 0.4),
})


def ellipse(rx, rz, y, n=14, z=0.0):
    return [Vector((math.cos(i / n * math.tau) * rx, y, z + math.sin(i / n * math.tau) * rz)) for i in range(n)]


def rod(b, p, q, r, mat, r1=None, sides=7):
    """Tige entre deux points, dans la matière voulue."""
    before = set(b.bm.faces)
    decor.add_limb(b, Vector(p), Vector(q), r, r if r1 is None else r1, sides)
    for f in b.bm.faces:
        if f not in before:
            f.material_index = b.slot(mat)


def barrel(b, x, y, z, r=0.30, h=0.86, mat="bois", tap=False):
    """Tonneau debout, plus large au milieu, trois cercles de fer."""
    cylinder(b, x, y, z, z + h * .5, r * .86, mat, segments=12, top_radius=r)
    cylinder(b, x, y, z + h * .5, z + h, r, mat, segments=12, top_radius=r * .86)
    for k, f in ((.10, .905), (.32, .975), (.62, .985), (.86, .915)):
        cylinder(b, x, y, z + h * k, z + h * k + .035, r * f + .008, "metal", segments=12)
    cylinder(b, x, y, z + h, z + h + .012, r * .74, "coupe", segments=12)
    if tap:
        rod(b, (x, y - r * .9, z + h * .25), (x, y - r - .10, z + h * .24), .018, "cuivre")
        box(b, x - .03, y - r - .085, z + h * .24, x + .03, y - r - .07, z + h * .24 + .06, "cuivre")


def lying_barrel(b, x, z, r=0.25, length=0.62):
    """Tonneau couché, le fond vers la salle."""
    part = Builder()
    barrel(part, 0, 0, 0, r, length)
    turn = Matrix.Rotation(math.radians(90), 3, "X")
    b.merge(part.bm, lambda f: part.materials[f.material_index], lambda co: turn @ co + Vector((x, -.02, z)))
    part.bm.free()
    rod(b, (x, -.02 - length, z - r * .55), (x, -.12 - length, z - r * .60), .016, "cuivre")


# ───────────────────────────── Trophées : les têtes des vraies bêtes du jeu ─────────────────────────────

# créature : (place de la coupe au cou, inclinaison de cette coupe en degrés, taille finale en mètres)
TROPHIES = {
    "loup": (-1.02, 38, .62), "loup_alpha": (-1.02, 38, .76), "sanglier": (-1.10, 12, .62), "ours_brume": (-1.12, 18, .74),
    "cerf_brume": (-.92, 48, 1.05), "chacal_failles": (-1.02, 38, .66), "dragon_ancien": (-1.10, 40, 1.15),
    "ours_glace": (-1.12, 18, .78), "molosse_ombre": (-1.02, 38, .70), "traqueur_griffe_lame": (-1.02, 38, .68),
}


def trophy(creature):
    y, tilt, size = TROPHIES[creature]
    bpy.ops.import_scene.gltf(filepath=os.path.join(GENERATED, "creatures", creature + ".glb"))
    beast = max((o for o in bpy.data.objects if o.type == "MESH"), key=lambda o: len(o.vertex_groups) * 1000 + len(o.data.polygons))
    world = beast.matrix_world.copy()
    bm = bmesh.new()
    bm.from_mesh(beast.data)
    bm.transform(world)
    # Le plan passe par le cou et penche en arrière, comme lui ; on ne garde que ce qui est devant.
    normal = Matrix.Rotation(math.radians(-tilt), 3, "X") @ Vector((0, 1, 0))
    top = max(v.co.z for v in bm.verts if v.co.y < y)
    pivot = Vector((0, y, top * .72))
    bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=pivot, plane_no=normal, clear_outer=True)
    # Les pattes avant passent aussi devant le plan : on ne garde que ce qui tient à la tête.
    low, wide = top * CHEST.get(creature, .50), WIDTH.get(creature, 9)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < low or abs(v.co.x) > wide], context="VERTS")
    ring = [v for v in bm.verts if abs((v.co - pivot).dot(normal)) < .02 * top]
    # La bête relève le museau : le cou sort du mur en biais, sa coupe se perd dans l'écusson.
    turn = Matrix.Rotation(math.radians(tilt * .30), 3, "X")
    for v in bm.verts:
        v.co = turn @ (v.co - pivot)
    span = max(max(v.co[i] for v in bm.verts) - min(v.co[i] for v in bm.verts) for i in range(3))
    scale = size / span
    front = min(v.co.y for v in ring)
    middle = sum(v.co.z for v in ring) / len(ring)
    radius = max(abs(v.co.x) for v in ring) * scale
    for v in bm.verts:
        v.co = Vector((v.co.x, v.co.y - front, v.co.z - middle)) * scale
        v.co.y -= .045
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.y > .25], context="VERTS")
    mesh = bpy.data.meshes.new("tete")
    bm.to_mesh(mesh)
    bm.free()
    for m in beast.data.materials:
        # Le regard s'est éteint avec la bête.
        mesh.materials.append(decor.material("nuit") if m.name.split(".")[0] in ("mana", "mana_violet", "braise", "lave", "lave_claire") else m)
    head = bpy.data.objects.new("tete", mesh)
    b = Builder()
    w, h = radius * 1.30, radius * 1.75
    shield = lambda k, y: [Vector((x * w * k, y, z * h * k)) for x, z in ((-1, .72), (-.55, .92), (0, 1.0), (.55, .92), (1, .72), (.92, -.15), (.55, -.72), (0, -1.12), (-.55, -.72), (-.92, -.15))]
    prism(b, shield(1.0, 0), Vector((0, -.022, 0)), "colombage")
    prism(b, shield(.86, -.020), Vector((0, -.020, 0)), "bois")
    box(b, -.055, -.052, -h * .98, .055, -.040, -h * .86, "or")
    plate = b.finish("trophy_" + creature)
    for name in [o.name for o in bpy.data.objects if o not in (plate, head)]:
        bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
    bpy.context.scene.collection.objects.link(head)
    bpy.ops.object.select_all(action="DESELECT")
    decor.finish_surface(plate, os.path.join("tavern", "plate.glb"))


    unify_colors(plate, head)
    head.select_set(True)
    plate.select_set(True)
    bpy.context.view_layer.objects.active = plate
    bpy.ops.object.join()
    return plate


# Les ailes du dragon et les épaules de l'ours débordent devant le plan de coupe.
WIDTH = {"dragon_ancien": .55, "ours_brume": .52, "ours_glace": .52, "chacal_failles": .50}
CHEST = {"sanglier": .30, "ours_brume": .36, "ours_glace": .36, "cerf_brume": .44, "dragon_ancien": .45}


def unify_colors(plate, head):
    """Les deux maillages doivent porter la même couche de couleurs, sinon la jonction en perd une."""
    names = [o.data.color_attributes.active_color.name if o.data.color_attributes.active_color else None for o in (plate, head)]
    if names[0] and names[1]:
        head.data.color_attributes[names[1]].name = names[0]
    elif names[0]:
        layer = head.data.color_attributes.new(names[0], plate.data.color_attributes[names[0]].data_type, plate.data.color_attributes[names[0]].domain)
        for c in layer.data:
            c.color = (1, 1, 1, 1)


def spider_trophy():
    """Pattes de tisseuse en éventail : ce qu'il reste d'une grosse prise."""
    b = Builder()
    prism(b, ellipse(.30, .22, 0, 10), Vector((0, -.03, 0)), "colombage")
    for k in range(7):
        a = math.radians(-12 + k * 34)
        d = Vector((math.cos(a), 0, math.sin(a)))
        knee = d * .34 + Vector((0, -.16, 0))
        rod(b, d * .06 + Vector((0, -.04, 0)), knee, .022, "encre", .016)
        rod(b, knee, d * .62 + Vector((0, -.07, -.05)), .016, "encre", .003)
        rod(b, knee * .97, knee * 1.03, .024, "piment")
    cylinder(b, 0, -.05, -.05, .05, .055, "or", segments=8)
    return b.finish("trophy_legs")


def horns():
    """Grandes cornes montées sur bois, un cercle de cuivre au milieu."""
    b = Builder()
    box(b, -.20, -.05, -.07, .20, 0, .07, "bois")
    box(b, -.05, -.065, -.075, .05, -.05, .075, "cuivre")
    for d in (-1, 1):
        points = [Vector((d * .16, -.05, 0)), Vector((d * .34, -.09, .02)), Vector((d * .50, -.11, .13)), Vector((d * .57, -.10, .30)), Vector((d * .53, -.08, .44))]
        for i, (p, q) in enumerate(zip(points, points[1:])):
            rod(b, p, q, .052 - i * .012, "os" if i < 3 else "encre", .040 - i * .012, 8)
    return b.finish("wall_horns")


# ───────────────────────────── Aux murs ─────────────────────────────


def frame(w, h, mat="or", back="colombage"):
    """Cadre vide : le jeu y glisse un tableau (nœud à −0,034 m du mur, à la taille exacte de l'ouverture)."""
    b = Builder()
    x, z, e = w / 2, h / 2, .055
    box(b, -x, -.028, -z, x, 0, z, back)
    for x0, z0, x1, z1 in ((-x - e, -z - e, x + e, -z), (-x - e, z, x + e, z + e), (-x - e, -z, -x, z), (x, -z, x + e, z)):
        box(b, x0, -.060, z0, x1, 0, z1, mat)
    for sx in (-1, 1):
        for sz in (-1, 1):
            box(b, sx * (x + e / 2) - .042, -.068, sz * (z + e / 2) - .042, sx * (x + e / 2) + .042, 0, sz * (z + e / 2) + .042, mat)
    return b.finish("wall_frame")


def crossed(kind):
    """Deux armes de parade en croix derrière un écu."""
    b = Builder()
    for d in (-1, 1):
        a = math.radians(90 + d * 42)
        u = Vector((math.cos(a), 0, math.sin(a)))
        y = Vector((0, -.045 - (.016 if d > 0 else 0), 0))
        if kind == "swords":
            rod(b, u * -.42 + y, u * -.26 + y, .016, "tapis")
            rod(b, u * -.46 + y, u * -.42 + y, .026, "or")
            side = Vector((-u.z, 0, u.x))
            rod(b, u * -.25 + side * .10 + y, u * -.25 - side * .10 + y, .014, "or")
            prism(b, [u * -.25 + side * .026 + y, u * .50 + side * .020 + y, u * .60 + y, u * .50 - side * .020 + y, u * -.25 - side * .026 + y], Vector((0, -.010, 0)), "metal")
        else:
            rod(b, u * -.56 + y, u * .56 + y, .017, "bois")
            rod(b, u * .56 + y, u * .74 + y, .034, "metal", .003, 4)
    prism(b, [Vector((x * .20, -.066, z * .24)) for x, z in ((-1, 1), (0, 1.12), (1, 1), (.94, 0), (0, -1.2), (-.94, 0))], Vector((0, -.022, 0)), "volet" if kind == "swords" else "toile_rouge")
    prism(b, ellipse(.055, .055, -.086, 8), Vector((0, -.022, 0)), "or")
    return b.finish("wall_" + kind)


def shelf(seed):
    """Étagère à bibelots : pots, chopes, livres, une petite lanterne."""
    rng = random.Random(seed)
    b = Builder()
    box(b, -.62, -.24, -.02, .62, 0, .02, "colombage")
    for x in (-.48, .48):
        prism(b, [Vector((x - .02, 0, -.02)), Vector((x - .02, -.20, -.02)), Vector((x - .02, 0, -.22))], Vector((.04, 0, 0)), "colombage")
    x = -.54
    while x < .50:
        kind = rng.choice(("pot", "book", "mug", "jar"))
        if kind == "book":
            for _ in range(rng.randint(2, 4)):
                w = rng.uniform(.03, .05)
                box(b, x, -.18, .02, x + w, -.04, .02 + rng.uniform(.16, .22), rng.choice(("tapis", "volet", "bois", "laine_verte")))
                x += w + .004
            x += .05
        elif kind == "mug":
            hall.add_mug(b, x + .05, -.12, .02)
            x += .17
        else:
            r = rng.uniform(.045, .07)
            cylinder(b, x + r, -.12, .02, .02 + r * 2.0, r, rng.choice(("etain", "verre_ambre", "verre_vert", "cuivre")), segments=9, top_radius=r * (.65 if kind == "jar" else 1.12))
            x += r * 2 + .05
    return b.finish("wall_shelf")


def tapestry(mat, trim, sign):
    """Tenture pendue à sa tringle, un motif cousu dessus."""
    b = Builder()
    rod(b, (-.62, -.05, .82), (.62, -.05, .82), .020, "colombage")
    for x in (-.62, .62):
        cylinder(b, x, -.05, .79, .85, .036, "or", segments=8)
    n = 8
    # Des plis verticaux : la tenture n'est pas une planche.
    for k in range(n):
        x0, x1 = -.54 + 1.08 * k / n, -.54 + 1.08 * (k + 1) / n
        y0, y1 = -.045 - .018 * (k % 2), -.045 - .018 * ((k + 1) % 2)
        low = -.72 - (.07 if k % 2 else .02)
        prism(b, [Vector((x0, y0, .81)), Vector((x1, y1, .81)), Vector((x1, y1, low)), Vector((x0, y0, low))], Vector((0, .010, 0)), mat)
        prism(b, [Vector((x0, y0 - .004, -.52)), Vector((x1, y1 - .004, -.52)), Vector((x1, y1 - .004, -.60)), Vector((x0, y0 - .004, -.60))], Vector((0, .006, 0)), trim)
        prism(b, [Vector((x0, y0 - .004, .70)), Vector((x1, y1 - .004, .70)), Vector((x1, y1 - .004, .64)), Vector((x0, y0 - .004, .64))], Vector((0, .006, 0)), trim)
    shape = {
        "mug": [(-.16, -.20), (.14, -.20), (.17, .18), (-.19, .18)],
        "leaf": [(0, -.30), (.17, -.05), (.12, .14), (0, .32), (-.12, .14), (-.17, -.05)],
        "wave": [(-.30, -.10), (-.10, .12), (.06, -.02), (.30, .20), (.30, .02), (.06, -.20), (-.10, -.06), (-.30, -.26)],
    }[sign]
    prism(b, [Vector((x, -.076, z + .06)) for x, z in shape], Vector((0, .010, 0)), trim)
    if sign == "mug":
        for x0, z0, x1, z1 in ((.15, .10, .29, .15), (.24, -.08, .29, .10), (.14, -.10, .29, -.06)):
            box(b, x0, -.076, z0 + .06, x1, -.066, z1 + .06, trim)
        for x, r in ((-.13, .07), (-.02, .09), (.09, .07)):
            prism(b, [Vector((x + math.cos(i / 9 * math.tau) * r, -.080, .27 + math.sin(i / 9 * math.tau) * r)) for i in range(9)], Vector((0, .010, 0)), "toile_creme")
    return b.finish("wall_tapestry")


def garlands():
    """Tresses d'ail, piments et bouquets pendus à une latte."""
    rng = random.Random(3)
    b = Builder()
    box(b, -.52, -.05, .40, .52, 0, .45, "colombage")
    for x, kind, long in ((-.42, "ail", 6), (-.21, "herbe", 1), (0, "piment", 9), (.21, "ail", 7), (.42, "herbe", 1)):
        rod(b, (x, -.06, .42), (x, -.06, .34), .006, "filet", sides=4)
        if kind == "ail":
            for k in range(long):
                s = 1 if k % 2 else -1
                cylinder(b, x + s * .030, -.07, .26 - k * .075, .34 - k * .075, .040, "ail", segments=7, top_radius=.010)
        elif kind == "piment":
            for k in range(long):
                a = k * 2.4
                rod(b, (x, -.07, .34 - k * .045), (x + math.cos(a) * .055, -.07 - abs(math.sin(a)) * .03, .25 - k * .045), .016, "piment", .003, 5)
        else:
            cylinder(b, x, -.075, -.02, .34, .085, "sauge_seche", segments=7, top_radius=.018)
            cylinder(b, x, -.075, .23, .26, .040, "tapis", segments=7)
    return b.finish("wall_garlands")


def net():
    """Filet de pêche, deux flotteurs et une rame."""
    b = Builder()
    n = 7
    at = lambda i, k: Vector((-.60 + 1.2 * i / n, -.03 - .02 * ((i + k) % 2), .42 - .72 * k / 5 - .20 * math.sin(math.pi * i / n) * (.4 + k / 5)))
    for i in range(n + 1):
        for k in range(6):
            if i < n:
                rod(b, at(i, k), at(i + 1, k), .006, "filet", sides=4)
            if k < 5:
                rod(b, at(i, k), at(i, k + 1), .006, "filet", sides=4)
    for x, z in ((-.35, .02), (.22, -.12), (.46, .22)):
        cylinder(b, x, -.07, z - .055, z + .055, .05, "piment" if x > 0 else "laine_ocre", segments=8, top_radius=.035)
    rod(b, (-.72, -.06, -.36), (.44, -.06, .46), .018, "bois")
    prism(b, [Vector((.42, -.05, .40)), Vector((.72, -.05, .58)), Vector((.68, -.05, .70)), Vector((.37, -.05, .48))], Vector((0, -.020, 0)), "bois")
    return b.finish("wall_net")


def pans():
    """Casseroles de cuivre et louches sur leur barre."""
    b = Builder()
    rod(b, (-.58, -.06, .30), (.58, -.06, .30), .014, "metal")
    for x in (-.55, .55):
        box(b, x - .02, -.06, .27, x + .02, 0, .33, "metal")
    for x, r in ((-.42, .13), (-.13, .10), (.13, .15)):
        rod(b, (x, -.05, .29), (x, -.05, .05), .010, "metal")
        prism(b, [Vector((x + math.cos(i / 12 * math.tau) * r, -.03, .06 - r + math.sin(i / 12 * math.tau) * r)) for i in range(12)], Vector((0, -.055, 0)), "cuivre")
        prism(b, [Vector((x + math.cos(i / 12 * math.tau) * r * .85, -.082, .06 - r + math.sin(i / 12 * math.tau) * r * .85)) for i in range(12)], Vector((0, -.006, 0)), "cendre")
    for x in (.36, .47):
        rod(b, (x, -.05, .29), (x, -.05, -.12), .008, "etain")
        cylinder(b, x, -.06, -.19, -.12, .025, "etain", segments=8, top_radius=.045)
    return b.finish("wall_pans")


def wheel():
    """Vieille roue de chariot."""
    b = Builder()
    n, r = 14, .46
    for i in range(n):
        a0, a1 = i / n * math.tau, (i + 1) / n * math.tau
        p = lambda a, k: Vector((math.cos(a) * k, -.02, math.sin(a) * k))
        prism(b, [p(a0, r), p(a1, r), p(a1, r - .07), p(a0, r - .07)], Vector((0, -.055, 0)), "bois")
        prism(b, [p(a0, r + .012), p(a1, r + .012), p(a1, r), p(a0, r)], Vector((0, -.050, 0)), "metal")
    for i in range(8):
        a = i / 8 * math.tau
        rod(b, (math.cos(a) * .05, -.05, math.sin(a) * .05), (math.cos(a) * (r - .05), -.05, math.sin(a) * (r - .05)), .020, "colombage")
    prism(b, ellipse(.075, .075, -.015, 10), Vector((0, -.095, 0)), "bois")
    prism(b, ellipse(.040, .040, -.105, 8), Vector((0, -.025, 0)), "metal")
    return b.finish("wall_wheel")


def sconce():
    """Applique : une lanterne de fer et sa flamme."""
    b = Builder()
    box(b, -.05, -.02, -.16, .05, 0, .16, "metal")
    rod(b, (0, -.02, .10), (0, -.20, .12), .012, "metal")
    decor.lantern(b, 0, -.20, -.16, .9)
    return b.finish("wall_sconce")


def pick():
    """Outils de mineur : pioche, pelle, lampe et corde."""
    b = Builder()
    rod(b, (-.40, -.05, -.42), (.24, -.05, .36), .019, "bois")
    for d, q in ((1, (.42, -.05, .10)), (-1, (-.06, -.05, .50))):
        rod(b, (.20, -.05, .32), q, .034, "metal", .006, 6)
    rod(b, (.40, -.075, -.42), (-.24, -.075, .30), .017, "bois")
    prism(b, [Vector((x, -.065, z)) for x, z in ((-.17, .28), (-.29, .22), (-.42, .40), (-.36, .52), (-.24, .44))], Vector((0, -.016, 0)), "metal")
    n = 16
    for turn in range(3):
        for i in range(n):
            a0, a1 = i / n * math.tau, (i + 1) / n * math.tau
            r = .13 - turn * .012
            rod(b, (math.cos(a0) * r, -.10 - turn * .014, -.30 + math.sin(a0) * r), (math.cos(a1) * r, -.10 - turn * .014, -.30 + math.sin(a1) * r), .011, "filet", sides=4)
    return b.finish("wall_miner")


# ───────────────────────────── Au sol, contre les murs ─────────────────────────────


def barrels(kind):
    b = Builder()
    if kind == "stack":
        # Trois couchés, deux par-dessus, sur leur chantier.
        for x in (-.62, .62):
            box(b, x - .05, -.62, 0, x + .05, -.04, .08, "colombage")
        for x in (-.54, 0, .54):
            lying_barrel(b, x, .32)
        for x in (-.27, .27):
            lying_barrel(b, x, .77)
    elif kind == "pair":
        barrel(b, -.34, -.34, 0, .31, .90, tap=True)
        barrel(b, .32, -.33, 0, .28, .78, "plancher_c")
        hall.candle(b, .26, -.30, .80, .12)
        hall.add_mug(b, .40, -.40, .792)
    else:
        barrel(b, 0, -.36, 0, .33, .92, tap=True)
    return b.finish("floor_barrels")


def crates():
    """Caisses, sacs de grain et un panier de pommes."""
    b = Builder()
    for x, y, z, s, turn in ((-.36, -.34, 0, .58, 4), (-.30, -.32, .58, .42, -9), (.34, -.30, 0, .46, 12)):
        part = Builder()
        h = s / 2
        box(part, -h, -h, 0, h, h, s, "bois")
        for k in range(2):
            for d in (-1, 1):
                box(part, -h - .015, d * h - .012 * (d < 0) - .003, s * (.12 + .62 * k), h + .015, d * h + .012 * (d > 0) + .003, s * (.12 + .62 * k) + .07, "colombage")
        m = Matrix.Rotation(math.radians(turn), 3, "Z")
        b.merge(part.bm, lambda f: part.materials[f.material_index], lambda co: m @ co + Vector((x, y, z)))
        part.bm.free()
    cylinder(b, .34, -.30, .46, .60, .15, "filet", segments=10, top_radius=.19)
    for k, (x, y) in enumerate(((-.07, -.05), (.06, -.07), (.02, .07), (-.08, .07), (.10, .03), (.0, .0))):
        cylinder(b, .34 + x, -.30 + y, .57 + (k == 5) * .05, .66 + (k == 5) * .05, .045, "piment" if k % 3 else "laine_ocre", segments=8, top_radius=.030)
    return b.finish("floor_crates")


def sacks():
    b = Builder()
    for x, y, z, r, h, mat in ((-.40, -.30, 0, .24, .48, "toile_creme"), (.08, -.28, 0, .26, .52, "filet"), (.46, -.32, 0, .20, .40, "toile_creme"), (-.12, -.34, .44, .20, .36, "toile_creme")):
        cylinder(b, x, y, z, z + h * .55, r * .92, mat, segments=9, top_radius=r)
        cylinder(b, x, y, z + h * .55, z + h * .88, r, mat, segments=9, top_radius=r * .30)
        cylinder(b, x, y, z + h * .86, z + h, r * .26, mat, segments=7, top_radius=r * .48)
        cylinder(b, x, y, z + h * .84, z + h * .89, r * .33, "tapis", segments=8)
    return b.finish("floor_sacks")


def firewood():
    """Le bois du feu, sous sa claie, et la hache du matin."""
    rng = random.Random(9)
    b = Builder()
    for x in (-.70, .64):
        box(b, x, -.40, 0, x + .06, -.02, .98, "colombage")
    box(b, -.70, -.40, .04, .70, -.02, .09, "colombage")
    for row in range(5):
        for k in range(8 - row % 2):
            x, z, r = -.55 + k * .158 + (row % 2) * .079, .175 + row * .142, rng.uniform(.066, .078)
            long = rng.uniform(.33, .40)
            part = Builder()
            cylinder(part, 0, 0, 0, long, r, "tronc", segments=7)
            cylinder(part, 0, 0, long, long + .006, r * .86, "coupe", segments=7)
            m = Matrix.Rotation(math.radians(90), 3, "X") @ Matrix.Rotation(rng.uniform(0, 1), 3, "Z")
            b.merge(part.bm, lambda f: part.materials[f.material_index], lambda co: m @ co + Vector((x, -.02, z)))
            part.bm.free()
    return b.finish("floor_firewood")


def dresser():
    """Vaisselier : assiettes debout, pichets, tiroirs."""
    b = Builder()
    box(b, -.72, -.46, 0, .72, 0, .88, "bois")
    box(b, -.76, -.50, .88, .76, 0, .93, "colombage")
    for x in (-.70, .02):
        box(b, x + .02, -.475, .08, x + .66, -.46, .54, "plancher_c")
        box(b, x + .02, -.475, .60, x + .66, -.46, .82, "plancher_c")
        for z in (.36, .71):
            box(b, x + .31, -.495, z, x + .37, -.475, z + .03, "cuivre")
    for x in (-.72, .68):
        box(b, x, -.26, .93, x + .04, 0, 2.02, "bois")
    box(b, -.72, -.02, .93, .72, 0, 2.02, "colombage")
    for z in (1.40, 1.78):
        box(b, -.72, -.25, z, .72, 0, z + .03, "bois")
    box(b, -.78, -.30, 2.02, .78, 0, 2.08, "colombage")
    for z in (1.43, 1.81 - .85):
        for k in range(5):
            x = -.54 + k * .27
            prism(b, [Vector((x + math.cos(i / 12 * math.tau) * .115, -.07, z + .125 + math.sin(i / 12 * math.tau) * .115)) for i in range(12)], Vector((0, -.014, .0)), "etain" if z > 1.2 else "toile_creme")
            prism(b, [Vector((x + math.cos(i / 10 * math.tau) * .070, -.086, z + .125 + math.sin(i / 10 * math.tau) * .070)) for i in range(10)], Vector((0, -.005, .0)), "volet" if z < 1.2 else "etain")
    for x, r in ((-.50, .07), (-.10, .09), (.42, .08)):
        cylinder(b, x, -.13, 1.81, 1.81 + r * 1.5, r, "cuivre", segments=9, top_radius=r * .6)
    return b.finish("floor_dresser")


def rack():
    """Râtelier d'entrée : huit crans, une barre haute et une auge ; le jeu y range les armes des clients."""
    b = Builder()
    for x in (-1.0, .94):
        box(b, x, -.42, 0, x + .06, -.02, .10, "colombage")
        box(b, x, -.10, 0, x + .06, -.02, 1.22, "colombage")
    box(b, -1.0, -.42, .10, 1.0, -.10, .13, "bois")
    box(b, -1.0, -.44, .10, 1.0, -.41, .22, "colombage")
    box(b, -1.0, -.12, .66, 1.0, -.02, .72, "bois")
    box(b, -1.04, -.12, 1.16, 1.04, -.02, 1.24, "colombage")
    for k in range(9):
        x = -.96 + k * .24
        box(b, x - .012, -.20, .665, x + .012, -.12, .715, "colombage")
    # Une pancarte : le jeu parle à tout le monde, même à qui ne lit pas.
    box(b, -.26, -.045, 1.30, .26, -.015, 1.54, "bois")
    for d in (-1, 1):
        u = Vector((d * .70, 0, .72))
        rod(b, Vector((0, -.055, 1.42)) - u * .12, Vector((0, -.055, 1.42)) + u * .12, .010, "or", .003, 5)
    return b.finish("floor_rack")


def coat():
    """Patère : deux manteaux, un chapeau, un sac."""
    b = Builder()
    box(b, -.60, -.03, .30, .60, 0, .42, "bois")
    for x in (-.45, -.15, .15, .45):
        rod(b, (x, -.03, .35), (x, -.11, .39), .011, "metal")
    for x, mat, long in ((-.45, "laine_bleue", .92), (.15, "laine_verte", 1.02)):
        n = 6
        for k in range(n):
            a0, a1 = -.5 + k / n, -.5 + (k + 1) / n
            y = lambda a: -.05 - .10 * math.cos(a * math.pi) - .02 * (round(a * n) % 2)
            prism(b, [Vector((x + a0 * .14, y(a0) * .8, .37)), Vector((x + a1 * .14, y(a1) * .8, .37)), Vector((x + a1 * .40, y(a1), .37 - long)), Vector((x + a0 * .40, y(a0), .37 - long))], Vector((0, .018, 0)), mat)
    cylinder(b, -.15, -.12, .30, .32, .15, "cuir" if "cuir" in decor.PALETTE else "bois", segments=12)
    cylinder(b, -.15, -.12, .32, .43, .085, "bois", segments=10, top_radius=.06)
    cylinder(b, .45, -.11, -.02, .24, .12, "filet", segments=8, top_radius=.08)
    rod(b, (.40, -.10, .22), (.45, -.09, .38), .010, "bois")
    rod(b, (.50, -.10, .22), (.45, -.09, .38), .010, "bois")
    return b.finish("wall_coats")


def broom():
    """Balai, seau et serpillière, oubliés là."""
    b = Builder()
    rod(b, (-.20, -.26, .30), (-.10, -.03, 1.42), .014, "bois")
    cylinder(b, -.215, -.29, 0, .34, .13, "chaume", segments=8, top_radius=.035)
    cylinder(b, -.21, -.28, .27, .31, .055, "tapis", segments=8)
    cylinder(b, .22, -.26, 0, .28, .13, "bois", segments=10, top_radius=.165)
    for z in (.05, .20):
        cylinder(b, .22, -.26, z, z + .025, .142 + z * .12, "metal", segments=10)
    cylinder(b, .22, -.26, .27, .285, .15, "toile_creme", segments=9, top_radius=.10)
    return b.finish("floor_broom")


def stairs():
    """L'escalier des chambres : il monte derrière un pan de bois ; les voyageurs y disparaissent le soir."""
    b = Builder()
    w = 1.15
    for k in range(9):
        box(b, 0, -w, k * .19, 3.0 - k * .30, 0, (k + 1) * .19, "bois" if k % 2 else "plancher_c")
        box(b, 3.0 - k * .30 - .30, -w - .02, (k + 1) * .19 - .035, 3.03 - k * .30, 0, (k + 1) * .19 + .006, "colombage")
    # En haut, une porte sombre dans un pan de colombage.
    box(b, 0, -w - .02, 0, .12, 0, 3.9, "enduit")
    box(b, .10, -w + .12, 1.71, .135, -.14, 3.55, "nuit")
    for y in (-w, -.12):
        box(b, .08, y, 0, .20, y + .12, 3.9, "colombage")
    box(b, .08, -w, 3.55, .20, 0, 3.70, "colombage")
    for k in range(5):
        x = 2.85 - k * .60
        z = (3.0 - x) / .30 * .19
        box(b, x - .03, -w - .045, max(0, z), x + .03, -w + .015, z + 1.0, "colombage")
    rod(b, (2.88, -w - .015, 1.06), (.20, -w - .015, 2.74), .038, "bois")
    cylinder(b, 2.85, -w - .015, 1.0, 1.14, .06, "bois", segments=8, top_radius=.045)
    return b.finish("tavern_stairs")


# ───────────────────────────── En main ─────────────────────────────


# Dans le poing droit, −X part vers l'avant et Z monte ; l'origine est au creux de la main. Ces objets suivent
# l'échelle du personnage : on les grossit d'autant (comme la chope du hall).
HELD = 1.35


def in_hand(b, name):
    obj = b.finish(name)
    obj.scale = (HELD,) * 3
    decor.apply_scale(obj)
    return obj


def spoon():
    b = Builder()
    rod(b, (.050, 0, .006), (-.125, 0, -.010), .008, "bois", .006, 6)
    prism(b, [Vector((-.145 + math.cos(i / 9 * math.tau) * .030, math.sin(i / 9 * math.tau) * .021, -.016)) for i in range(9)], Vector((0, 0, .012)), "bois")
    prism(b, [Vector((-.145 + math.cos(i / 9 * math.tau) * .022, math.sin(i / 9 * math.tau) * .015, -.004)) for i in range(9)], Vector((0, 0, .006)), "viande")
    return in_hand(b, "spoon")


def drumstick():
    """La cuisse rôtie, tenue par l'os."""
    b = Builder()
    rod(b, (.035, 0, 0), (-.080, 0, 0), .010, "os", .010, 6)
    rod(b, (.030, 0, 0), (.050, 0, 0), .017, "os", .013, 6)
    rod(b, (-.050, 0, 0), (-.110, 0, 0), .016, "viande", .040, 8)
    rod(b, (-.110, 0, 0), (-.180, 0, 0), .040, "viande", .016, 8)
    return in_hand(b, "drumstick")


def goblet(held):
    b = Builder()
    x, z = (-.030, -.050) if held else (0, 0)
    cylinder(b, x, 0, z, z + .012, .034, "etain", segments=9, top_radius=.030)
    cylinder(b, x, 0, z + .012, z + .040, .010, "etain", segments=7)
    cylinder(b, x, 0, z + .040, z + .110, .022, "etain", segments=9, top_radius=.040)
    cylinder(b, x, 0, z + .108, z + .1105, .034, "tapis", segments=9)
    return in_hand(b, "goblet_held") if held else b.finish("goblet")


def rag():
    """Chiffon à faire briller, sous la paume."""
    b = Builder()
    for k in range(3):
        a = k * 1.9
        prism(b, [Vector((math.cos(a + q) * r - .06, math.sin(a + q) * r, -.045 - k * .007)) for q, r in ((0, .075), (1.1, .060), (2.3, .080), (3.6, .062), (4.9, .070))], Vector((0, 0, .008)), "laine_ocre" if k % 2 else "tapis")
    return in_hand(b, "rag")


def bottle(held):
    b = Builder()
    x, z = (-.035, -.110) if held else (0, 0)
    cylinder(b, x, 0, z, z + .17, .042, "verre_vert", segments=9)
    cylinder(b, x, 0, z + .17, z + .215, .042, "verre_vert", segments=9, top_radius=.016)
    cylinder(b, x, 0, z + .215, z + .275, .016, "verre_vert", segments=8)
    cylinder(b, x, 0, z + .05, z + .12, .0435, "papier", segments=9)
    return in_hand(b, "bottle_held") if held else b.finish("bottle")


MODELS = {
    **{"trophy_" + name: (lambda n=name: trophy(n)) for name in TROPHIES},
    "trophy_legs": spider_trophy, "wall_horns": horns,
    "wall_frame_wide": lambda: frame(1.30, .72), "wall_frame_tall": lambda: frame(.62, .82, "bois", "colombage"),
    "wall_swords": lambda: crossed("swords"), "wall_spears": lambda: crossed("spears"), "wall_shelf_a": lambda: shelf(2), "wall_shelf_b": lambda: shelf(7),
    "wall_tapestry_mug": lambda: tapestry("laine_verte", "laine_ocre", "mug"), "wall_tapestry_leaf": lambda: tapestry("laine_ocre", "laine_verte", "leaf"), "wall_tapestry_wave": lambda: tapestry("laine_bleue", "toile_creme", "wave"),
    "wall_garlands": garlands, "wall_net": net, "wall_pans": pans, "wall_wheel": wheel, "wall_sconce": sconce, "wall_miner": pick, "wall_coats": coat,
    "floor_barrel": lambda: barrels("one"), "floor_barrels_pair": lambda: barrels("pair"), "floor_barrels_stack": lambda: barrels("stack"),
    "floor_crates": crates, "floor_sacks": sacks, "floor_firewood": firewood, "floor_dresser": dresser, "floor_rack": rack, "floor_broom": broom, "tavern_stairs": stairs,
    "spoon": spoon, "drumstick": drumstick, "goblet_held": lambda: goblet(True), "goblet": lambda: goblet(False), "rag": rag, "bottle": lambda: bottle(False), "bottle_held": lambda: bottle(True),
}


def main():
    only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    for name, build in MODELS.items():
        if only and name not in only:
            continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj = build()
        obj.name = name
        if name.startswith("trophy_") and name != "trophy_legs":
            # Déjà fini : la tête garde les couleurs et les facettes de la bête.
            decor.finish_surface = lambda *_: None
        decor.export(obj, os.path.join(GENERATED, "tavern", name + ".glb"))
        decor.finish_surface = FINISH


FINISH = decor.finish_surface

if __name__ == "__main__":
    main()
