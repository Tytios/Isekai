"""Bâtit la scène de la capitale (`Scenes/Town/Capital.tscn`) : pose les modèles de `generer_capitale.py` le long des rues.

Le tracé des rues est lu dans `VillagePlan.cs` : il n'est écrit qu'une fois. Les grands édifices et les lieux des
habitants sont placés à la main ; les maisons remplissent les parcelles, selon leur quartier, sans jamais mordre sur
une rue ni sur une autre maison. Même graine, même ville.

Usage : blender -b -P batir_capitale.py
"""
import json
import math
import os
import random
import re
import struct
import sys

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
SCALE = 8.0
WALL = 86.0       # distance du centre au milieu de la muraille
GATE_HALF = 9.6   # demi-largeur de la porte et de ses tours

plan = open(os.path.join(ROOT, "Source", "Isekai.Simulation", "Town", "VillagePlan.cs"), encoding="utf-8").read()
plan = plan[plan.index("VillagePlan Capital = new()"):]
plan = plan[:plan.index("};\n\n    private VillagePlan()")]
NUM = r"(-?[\d.]+)f"
STREETS = [tuple(map(float, m)) for m in re.findall(rf"new\(new\({NUM}, {NUM}\), new\({NUM}, {NUM}\), {NUM}\)", plan)]
PLAZAS = [tuple(map(float, m)) for m in re.findall(rf"new\(new\({NUM}, {NUM}\), {NUM}, {NUM}\)", plan)]
assert len(STREETS) >= 10 and len(PLAZAS) == 2, "tracé illisible"



def extent(kind, name):
    """Emprise d'un modèle, lue dans son fichier : demi-largeur, avant (façade, vers -Z), arrière."""
    data = open(os.path.join(ROOT, "Assets", "Models", "Generated", kind, name + ".glb"), "rb").read()
    head = json.loads(data[20:20 + struct.unpack("<I", data[12:16])[0]])
    corners = [(a["min"], a["max"]) for m in head["meshes"] for p in m["primitives"] for a in [head["accessors"][p["attributes"]["POSITION"]]]]
    return (max(max(abs(low[0]), abs(high[0])) for low, high in corners), -min(low[2] for low, _ in corners), max(high[2] for _, high in corners))


# Les édifices repris des villages, et leur échelle là-bas.
VILLAGE = {"stable": 7.0, "smelter": 7.0, "training_hall": 7.0}

nodes, taken, used = [], [], {}
rng = random.Random(20261225)


def resource(kind, name):
    key = f"{kind}/{name}"
    used.setdefault(key, f"m{len(used) + 1}")
    return used[key]


def rect(x, z, yaw, half, front, back):
    """Emprise d'un modèle tourné d'un multiple de 90° ; façade vers -Z à 0°, comme les autres villages."""
    s, c = round(math.sin(math.radians(yaw))), round(math.cos(math.radians(yaw)))
    fx, fz = -s, -c
    cx, cz = x + fx * (front - back) / 2, z + fz * (front - back) / 2
    deep = (front + back) / 2
    return (cx - (half if c else deep), cz - (deep if c else half), cx + (half if c else deep), cz + (deep if c else half))


def off_street(street, x, z):
    x0, z0, x1, z1, half = street
    return max((min(x0, x1) - half if x0 == x1 else min(x0, x1)) - x, x - (max(x0, x1) + half if x0 == x1 else max(x0, x1)),
               (min(z0, z1) if x0 == x1 else z0 - half) - z, z - (max(z0, z1) if x0 == x1 else z0 + half))


def paved(x, z):
    return min([math.hypot(x - a, z - b) - r for a, b, r, _ in PLAZAS] + [off_street(s, x, z) for s in STREETS])


def fits(r, gap=.35, street=.25):
    x0, z0, x1, z1 = r
    if any(math.hypot(x, z) > WALL - 5.0 for x in (x0, x1) for z in (z0, z1)):
        return False
    if any(x0 < b + gap and a - gap < x1 and z0 < d + gap and c - gap < z1 for a, c, b, d in taken):
        return False
    steps = 9
    return all(paved(x0 + (x1 - x0) * i / steps, z0 + (z1 - z0) * j / steps) > street for i in range(steps + 1) for j in range(steps + 1))


def put(parent, name, kind, model, x, z, yaw=0.0, scale=SCALE, group=None, y=0.0):
    group_text = f' groups=["{group}"]' if group else ""
    lines = [f'[node name="{name}" parent="{parent}"{group_text} instance=ExtResource("{resource(kind, model)}")]', f"position = Vector3({x:.2f}, {y:.2f}, {z:.2f})"]
    if yaw:
        lines.append(f"rotation_degrees = Vector3(0, {yaw:.2f}, 0)")
    if scale != 1:
        lines.append(f"scale = Vector3({scale:.3f}, {scale:.3f}, {scale:.3f})")
    nodes.append((parent, "\n".join(lines)))


def lot(model, x, z, yaw, scale=None):
    kind = "village" if model in VILLAGE else "capital"
    scale = scale or VILLAGE.get(model, SCALE)
    return kind, scale, rect(x, z, yaw, *(side * scale for side in extent(kind, model)))


def build(name, model, x, z, yaw, scale=None, check=True):
    """Un édifice, sur sa parcelle."""
    kind, scale, r = lot(model, x, z, yaw, scale)
    assert not check or fits(r, gap=0, street=-.1), f"{name} mord sur une rue ou un voisin : {[round(c, 1) for c in r]}"
    taken.append(r)
    put("Buildings", name, kind, model, x, z, yaw, scale, "obstacle")
    return r


# ───────────────────────────── Enceinte ─────────────────────────────

SIDES = 16
corner = WALL / math.cos(math.pi / SIDES)
for side in range(SIDES):
    middle = side * math.tau / SIDES  # 0 : la porte, vers +Z
    a = [(math.sin(middle + s * math.pi / SIDES) * corner, math.cos(middle + s * math.pi / SIDES) * corner) for s in (-1, 1)]
    length = math.dist(*a)
    along = ((a[1][0] - a[0][0]) / length, (a[1][1] - a[0][1]) / length)
    spans = [(0.0, length)] if side else [(0.0, length / 2 - GATE_HALF + .4), (length / 2 + GATE_HALF - .4, length)]
    for start, end in spans:
        count = max(1, round((end - start) / 11.6))
        step = (end - start) / count
        for k in range(count):
            at = start + step * (k + .5)
            # L'extérieur du mur est vers +Y dans Blender, donc -Z : on le tourne vers la campagne.
            name = f"Wall{side}_{len(nodes)}"
            nodes.append(("Buildings", "\n".join([
                f'[node name="{name}" parent="Buildings" groups=["obstacle_wall"] instance=ExtResource("{resource("capital", "city_wall")}")]',
                f"position = Vector3({a[0][0] + along[0] * at:.2f}, 0, {a[0][1] + along[1] * at:.2f})",
                f"rotation_degrees = Vector3(0, {math.degrees(middle) + 180:.2f}, 0)",
                f"scale = Vector3({step / 11.6 * SCALE:.3f}, {SCALE}, {SCALE})"])))
    put("Buildings", f"Tower{side}", "capital", "city_tower", *a[1], math.degrees(middle), SCALE, "obstacle_round")
for s, name in ((-1, "GateWest"), (1, "GateEast")):
    put("Buildings", name, "capital", "gate_tower", s * 9.4, WALL, 180, SCALE, "obstacle")
put("Buildings", "GateArch", "capital", "gate_arch", 0, WALL, 180, SCALE)

# ───────────────────────────── Édifices ─────────────────────────────

build("Castle", "castle", 0, -62, 180, check=False)
put("Buildings", "LibraryDoor", "house", "library_door", 10.4, -46.1, 0, 1.15, "obstacle")  # la bibliothèque du roi (chapitre 1)
# L'aiguille de son horloge, à part : HamletView la tourne selon l'heure.
put("Buildings", "ClockHand", "capital", "clock_hand", 0, -62 + 1.686 * SCALE, 180, SCALE, y=1.13 * SCALE)
build("GuildHall", "city_guild", -16.2, -24.4, 180, 6.6)
build("Inn", "city_inn", 15.9, -22.2, 180)
# Sa porte donne sur la place du château, pas sur la muraille.
build("ManorWest", "manor", -18.2, -38.3, -90, 7.2)
build("ArcaneTower", "arcane_tower", 18.5, -37.6, 180)
build("Barracks", "barracks", 10.6, 70.0, 90)
build("Stable", "stable", -11.4, 69.2, -90)
build("TrainingHall", "training_hall", 19.6, 45, 90)
build("GreatForge", "great_forge", 39.0, 13.6, 90)
build("Smelter", "smelter", 62.2, -10.8, 90)
build("Lumber", "lumber_yard", 63.6, 12, 90)
build("Warehouse1", "warehouse", 42.9, -13.6, 90)
build("Warehouse2", "warehouse", 42.9, -25.6, 90, check=False)
# Terrains laissés libres : le marché, les parvis, la cour d'entraînement, les abords de la porte.
OPEN = [(-27.4, 3.3, -3, 15.6), (3, 3.3, 27.4, 15.6), (-27.4, -15.4, -3, -3.3), (3, -15.4, 27.4, -3.3), (4.6, 35, 14.4, 55), (-14, 76, 14, 86), (11.5, -45, 25.6, -30.2), (5, 60, 26, 82)]
taken += OPEN

# ───────────────────────────── Maisons ─────────────────────────────

HOMES = ["house_tile", "house_slate", "house_narrow", "house_wide", "house_tile", "house_narrow", "house_slate"]
SHOPS = ["house_shop", "house_slate", "house_shop", "house_wide", "house_narrow"]
TRADES = ["worker_house", "warehouse", "worker_house", "worker_house", "house_wide"]
RICH = ["house_shop", "manor", "house_slate", "house_shop"]


def pool(x, z):
    if z < -28 and abs(x) < 60:
        return RICH if x < 30 else TRADES
    if abs(x) < 29:
        return SHOPS
    return HOMES if x < 0 else TRADES


# Une maison dont la porte donnerait contre un mur se retourne.
TURNED = {"House38": (47.3, -37.6, 0)}
houses = 0
bag = {}
# Les commerces du marché tournent le dos à la rue du sud ; ensuite, chaque rue se garnit des deux côtés.
fronts = [((-27.4, 16.0), (-4.6, 16.0), 0), ((4.6, 16.0), (27.4, 16.0), 0)]
for x0, z0, x1, z1, half in STREETS:
    if x0 == x1:
        low, high = min(z0, z1), max(z0, z1)
        fronts += [((x0 - half - .7, low), (x0 - half - .7, high), -90), ((x0 + half + .7, low), (x0 + half + .7, high), 90)]
    else:
        low, high = min(x0, x1), max(x0, x1)
        fronts += [((low, z0 - half - .7), (high, z0 - half - .7), 180), ((low, z0 + half + .7), (high, z0 + half + .7), 0)]
for (xa, za), (xb, zb), yaw in fronts:
    length, at = math.dist((xa, za), (xb, zb)), 0.0
    way = ((xb - xa) / length, (zb - za) / length)
    back = (round(math.sin(math.radians(yaw))), round(math.cos(math.radians(yaw))))
    while at < length:
        x, z = xa + way[0] * at, za + way[1] * at
        choice = pool(x + back[0] * 5, z + back[1] * 5)
        key = id(choice)
        if not bag.get(key):
            bag[key] = rng.sample(choice, len(choice))
        for model in bag[key] + ["house_narrow"]:
            half_width, front, _ = (side * SCALE for side in extent("capital", model))
            shift = front + rng.uniform(0, .5)
            cx, cz = x + way[0] * half_width + back[0] * shift, z + way[1] * half_width + back[1] * shift
            if fits(lot(model, cx, cz, yaw)[2], gap=.5):
                houses += 1
                build(f"House{houses}", model, *TURNED.get(f"House{houses}", (cx, cz, yaw)))
                if model in bag[key]:
                    bag[key].remove(model)
                at += half_width * 2 + .4
                break
        else:
            at += .5
# Derrière les rues, des ruelles : une deuxième couronne de maisons, à deux pas les unes des autres.
spots = [(x, z) for x in range(-74, 75, 2) for z in range(-74, 81, 2)]
rng.shuffle(spots)
for x, z in spots:
    if rng.random() < .25:
        continue  # une cour, un arbre
    yaw = (-90 if x < 0 else 90) if abs(x) > abs(z) else (180 if z < 0 else 0)
    # La façade regarde la ville, pas la muraille.
    model = rng.choice(["house_narrow", "house_tile", "house_slate"] if x < 25 else ["worker_house", "house_narrow", "worker_house"])
    if fits(lot(model, x, z, yaw)[2], gap=1.7, street=1.2):
        houses += 1
        x, z, yaw = TURNED.get(f"House{houses}", (x, z, yaw))
        build(f"House{houses}", model, x, z, yaw)
taken = [r for r in taken if r not in OPEN]
# L'îlot du grand sanctuaire d'Élumine, le long de l'avenue : ses quatre maisons lui ont laissé la place. (Après coup : le
# reste de la ville ne bouge pas d'une pierre.)
SANCTUARY = (-26.9, 34.6, -5.0, 56.0)
inside = lambda x, z: SANCTUARY[0] < x < SANCTUARY[2] and SANCTUARY[1] < z < SANCTUARY[3]
nodes = [n for n in nodes if not ('name="House' in n[1] and inside(*map(float, re.search(r"position = Vector3\((\S+), \S+, (\S+)\)", n[1]).groups())))]
taken = [r for r in taken if not inside((r[0] + r[2]) / 2, (r[1] + r[3]) / 2)] + [SANCTUARY]
nodes.append(("Buildings", '[node name="Sanctuary" parent="Buildings" groups=["obstacle_feet"] instance=ExtResource("sanctuary")]\nposition = Vector3(-15.9, 0, 45.2)\nrotation_degrees = Vector3(0, -90, 0)'))

# ───────────────────────────── Place, marché, mobilier ─────────────────────────────

put("Buildings", "Fountain", "capital", "fountain", 0, 0, 0, SCALE, "obstacle_round")
stalls = [(-20.5, 7.6), (-14.6, 9.6), (-22.6, 12.6), (-9.4, 13.0), (14.6, 9.6), (20.5, 7.6), (22.6, 12.6), (9.4, 13.0)]
for k, (x, z) in enumerate(stalls):
    put("Buildings", f"Stall{k + 1}", "capital", "city_stall", x, z, 180 if z < 11 else 0, SCALE, "obstacle")
    taken.append((x - 3, z - 1.9, x + 3, z + 1.9))
count = 0


def prop(kind, model, x, z, yaw=0.0, scale=SCALE, group="obstacle", room=1.0, on_street=False):
    """Un objet de rue, s'il a la place."""
    global count
    r = (x - room, z - room, x + room, z + room)
    if any(r[0] < b and a < r[2] and r[1] < d and c < r[3] for a, c, b, d in taken) or (not on_street and paved(x, z) < room * .5) or math.hypot(x, z) > WALL - 3.4:
        return False
    count += 1
    taken.append(r)
    # Les roues du wagonnet sont faites pour des rails : sans eux, il flotterait.
    put("Decor", f"Prop{count}", kind, model, x, z, yaw, scale, group, -.09 * scale if model == "mine_cart" else 0)
    return True


for k in range(8):  # bancs et bacs fleuris autour de la fontaine
    a = math.radians(22.5 + 45 * k)
    x, z = math.sin(a) * 9.6, math.cos(a) * 9.6
    prop("capital", "bench" if k % 2 else "planter", x, z, math.degrees(a), SCALE, "obstacle_round", .9, on_street=True)
for z in range(22, 70, 12):  # pas devant la caserne ni l'écurie
    for s in (-1, 1):
        prop("capital", "banner_pole", s * 5.0, z, 0 if s > 0 else 180, SCALE, "obstacle_round", .85, on_street=True)  # la place de sa toile : ni dans un mur, ni devant une porte
for s in (-1, 1):
    for z in (-19.5, -29):
        prop("capital", "banner_pole", s * 4.5, z, 0 if s > 0 else 180, SCALE, "obstacle_round", .3)
    prop("capital", "sentry_box", s * 5.4, 80.2, 180, SCALE, "obstacle", .8)
    prop("capital", "sentry_box", s * 7.2, -44.6, 180, SCALE, "obstacle", .7, on_street=True)
    for x in (12.2, 22.4):
        prop("capital", "planter", s * x, -14.6 if s > 0 else -14.2, 0, SCALE, "obstacle", 1.0)
for x, z, yaw in ((9.6, 39, 80), (9.0, 43.5, 100), (9.8, 48, 95), (8.6, 52, 75)):
    prop("village", "training_dummy", x, z, yaw, 3.0, "obstacle_round", .5)
prop("village", "weapon_rack", 12.6, 53.6, 90, 1.0, "obstacle", 1.1)
prop("village", "notice_board", -8.4, 18.4, 0, 2.6, "obstacle", .8)
# Jardin de la tour des arcanes.
for x, z in ((13.4, -32.2), (24.2, -32.4), (24.6, -43.2), (12.8, -43.4)):
    prop("nature", "broadleaf_a", x, z, rng.uniform(0, 360), rng.uniform(6.5, 7.5), "obstacle_tree", .8)
# Bric-à-brac des métiers, puis un arbre dans les cours et contre la muraille.
CLUTTER = (("props", "crate", 6.0, .7), ("props", "sack", 7.0, .5), ("village", "ore_pile", 3.2, 2.5), ("village", "mine_cart", 4.2, 2.6))
tries = 0
while tries < 900:
    tries += 1
    a, far = rng.uniform(0, math.tau), 81 * math.sqrt(rng.random())
    x, z = math.sin(a) * far, math.cos(a) * far
    trade = x > 29 and z > -44
    if any(r[0] - .5 < x < r[2] + .5 and r[1] - .5 < z < r[3] + .5 for r in OPEN):
        continue
    if trade and tries % 3:
        kind, model, scale, room = CLUTTER[tries % 4 if tries % 5 else 0]
        prop(kind, model, x, z, rng.uniform(0, 360), scale * rng.uniform(.9, 1.1), "obstacle_round", room)
    elif not trade and tries % 2:
        model = ("broadleaf_a", "broadleaf_b", "broadleaf_a", "sapling_broad")[tries % 4]
        prop("nature", model, x, z, rng.uniform(0, 360), rng.uniform(6.0, 8.5), "obstacle_tree", 5.3 if model == "sapling_broad" else 2.9)  # sa ramure, pas seulement son tronc
    elif not trade and tries % 6 == 0:
        prop("capital", "planter", x, z, rng.choice((0, 90)), SCALE, "obstacle", 1.3)

# ───────────────────────────── Lieux, interactions, lampes ─────────────────────────────

# Les gens se tiennent là ; « yaw » : un poste tenu par une seule personne (0 regarde vers la porte de la ville).
PLACES = {
    "square": (4.8, 6.6), "well": (-5.4, 5.6), "market": (-13, 5.6), "tavern": (13, -13.2), "tavern_door": (15.9, -14.4), "hall_door": (-16, -14.6),
    "gate_west": (-3.4, 80.6, 0), "gate_east": (3.4, 80.6, 0), "gate": (2.0, 74.0), "barracks": (4.7, 71.2, -90), "castle_west": (-3.4, -44.0, 0), "castle_east": (3.4, -44.0, 0), "castle_square": (3.8, -36.4),
    "stall_a": (-14.6, 12.3, 180), "stall_b": (14.6, 12.3, 180), "stall_c": (20.5, 10.2, 180), "stall_d": (-9.4, 10.4, 0), "fountain": (-5.6, -4.4, 50), "bench": (7.6, -4.0, -60),
    "forge": (31.8, 13.6, -90), "forge_yard": (31.8, 20.4), "warehouse": (31.6, -13.6, -90), "smelter": (54.4, -9.5), "lumber": (54.6, 12, -90), "tower": (18.5, -31.0, 0), "manor": (-9.6, -35.6),
    "stable": (-4.6, 66.4, 90), "drill": (7.4, 45.6, 90), "west_street": (-30.4, 14.0), "west_corner": (-52.6, 2.0), "south_street": (-14, 58.4), "mill_street": (-30, 44.0), "ramparts": (53.6, 30.0),
}
HOMES_AT = {}
for text in [n for p, n in nodes if p == "Buildings" and 'name="House' in n]:
    x, z = map(float, re.search(r"position = Vector3\((\S+), \S+, (\S+)\)", text).groups())
    model = re.search(r'ExtResource\("(m\d+)"\)', text).group(1)
    model = next(k for k, v in used.items() if v == model).split("/")[1]
    yaw = float((re.search(r"rotation_degrees = Vector3\(0, (\S+), 0\)", text) or [0, 0])[1])
    front = extent("capital", model)[1] * SCALE + .9
    HOMES_AT[(x, z, model)] = (x - math.sin(math.radians(yaw)) * front, z - math.cos(math.radians(yaw)) * front)


def home(name, x, z, kinds=None):
    """La porte de la maison la plus proche d'un point : on y rentre le soir."""
    at = min((k for k in HOMES_AT if not kinds or k[2] in kinds), key=lambda k: math.dist(k[:2], (x, z)))
    PLACES[name] = HOMES_AT.pop(at)


for name, x, z in (("home_1", -40, 20), ("home_2", -38, 39), ("home_3", 40, 40), ("home_west", -62, 10), ("home_south", -20, 66), ("home_mill", -40, -15), ("home_trades", 45, 25), ("home_east", 62, -25), ("home_castle", -40, -36), ("home_market", -14, 22), ("home_shop", 14, 22)):
    home(name, x, z)
PLACES.update(temple_a=(-12.2, 42.9, -58), temple_b=(-12.2, 47.5, -122))
PLACES["home_library"] = (10.4, -44.3)
PLACES["temple_c"] = (-4.9, 46.4, 70)  # Sigrune, devant les marches
PLACES["home_tower"] = (18.5, -31.9)  # Théodora dort dans sa tour
INTERACTIONS = {
    "StableDoor": (-4.4, 69.4, "Stable", None, "voir les chevaux"), "MarketStall": (-20.5, 4.8, None, 1, "voir les étals de la grand-place"), "MarketStallEast": (20.5, 4.8, None, 1, "voir les étals de la grand-place"),
    "GuildDoor": (-16, -15.0, "Enter", None, "entrer au grand hall de la guilde"), "TavernDoor": (15.9, -14.8, "Enter", None, "entrer aux Trois Lanternes"),
    "Sanctuary": (-11.6, 45.2, "Shrine", None, "veiller un moment"),
    "Workshop": (32.0, 9.4, None, 5, "travailler à la grande forge"), "Training": (7.6, 41.4, None, 4, "s’entraîner avec la garde"),
}
lamps = []


def lamp(x, z, yaw, kind="Post"):
    if math.hypot(x, z) < WALL - 3 and all(math.dist((x, z), (a, b)) > 7 for a, b, *_ in lamps) and not any(r[0] - .2 < x < r[2] + .2 and r[1] - .2 < z < r[3] + .2 for r in taken) and paved(x, z) > -.35 and all(math.dist((x, z), p[:2]) > 1.6 for p in [*PLACES.values(), *HOMES_AT.values()]):  # jamais devant une porte
        lamps.append((x, z, yaw, kind))


for index, (x0, z0, x1, z1, half) in enumerate(STREETS):
    length = math.dist((x0, z0), (x1, z1))
    way = ((x1 - x0) / length, (z1 - z0) / length)
    side_yaw = 180 if x0 == x1 else -90
    for k in range(int(length // 11)):
        at = 6 + k * 11
        for s in ((-1, 1) if index == 0 else ((-1,) if k % 2 else (1,))):
            lamp(x0 + way[0] * at - way[1] * s * (half + .1), z0 + way[1] * at + way[0] * s * (half + .1), side_yaw if (s > 0) == (x0 == x1 and z0 < z1 or x0 != x1) else side_yaw + 180)
for k in range(8):
    a = math.radians(45 * k + 22.5)
    x, z = math.sin(a) * 16.4, math.cos(a) * 16.4
    lamp(x, z, math.degrees(a) + 90)
for x, z in ((-5.2, 82.6), (5.2, 82.6), (-6.4, -45.4), (6.4, -45.4), (31.4, 5.2), (31.4, 22.4)):
    lamps.append((x, z, 0, "Torch"))

out = ["[gd_scene format=3]", "", '[ext_resource type="Script" path="res://Scripts/Presentation/Town/HamletView.cs" id="script"]']
out += [f'[ext_resource type="PackedScene" path="res://Assets/Models/Generated/{key}.glb" id="{name}"]' for key, name in used.items()]
out += ['[ext_resource type="PackedScene" path="res://Scenes/Town/Parts/great_sanctuary.tscn" id="sanctuary"]']
out += ["", '[node name="Capital" type="Node3D"]', 'script = ExtResource("script")', ""]
for parent in ("Buildings", "Decor"):
    out += [f'[node name="{parent}" type="Node3D" parent="."]', ""]
    for owner, text in nodes:
        if owner == parent:
            out += [text, ""]


def marker(parent, name, x, z, yaw=0.0, facing=None, **meta):
    lines = [f'[node name="{name}" type="Marker3D" parent="{parent}"]', f"position = Vector3({x:.2f}, 0, {z:.2f})"]
    lines += [f"rotation_degrees = Vector3(0, {yaw:.1f}, 0)"] if yaw else []
    lines += [f"metadata/{k} = {json.dumps(v, ensure_ascii=False)}" for k, v in (("yaw", facing), *meta.items()) if v is not None]
    return ["\n".join(lines), ""]


out += ['[node name="Places" type="Node3D" parent="."]', ""]
for name, (x, z, *yaw) in PLACES.items():
    out += marker("Places", name, x, z, facing=float(yaw[0]) if yaw else None)
out += marker(".", "HeroStart", 0, 70)
out += ['[node name="Interactions" type="Node3D" parent="."]', ""]
for name, (x, z, kind, tab, prompt) in INTERACTIONS.items():
    out += marker("Interactions", name, x, z, kind=kind, tab=tab, prompt=prompt)
# Les portes des logis ont été posées à la main dans la scène : on les reprend, sinon la ville se ferme à chaque relance.
before = open(os.path.join(ROOT, "Scenes", "Town", "Capital.tscn"), encoding="utf-8").read()
doors = [part.strip() for part in re.split(r"\n(?=\[)", before) if 'parent="Interactions"' in part and "metadata/model" in part]
for door in doors:
    out += [door, ""]
out += ['[node name="Lamps" type="Node3D" parent="."]', ""]
for k, (x, z, yaw, kind) in enumerate(lamps):
    out += marker("Lamps", f"Lamp{k}", x, z, yaw, kind=kind)
# La flamme dans la main de la statue, puis quatre torches : deux dedans, deux à l'entrée.
out += ['[node name="StatueFlame" type="Marker3D" parent="Lamps"]\nposition = Vector3(-13.87, 13.0, 44.97)\nmetadata/kind = "Bowl"', ""]
for k, (x, z) in enumerate(((-19.0, 42.1), (-19.0, 48.3), (-5.2, 39.8), (-5.2, 50.6))):
    out += marker("Lamps", f"LampTemple{k}", x, z, kind="Torch")
open(os.path.join(ROOT, "Scenes", "Town", "Capital.tscn"), "w", encoding="utf-8", newline="\n").write("\n".join(out))
print(f"CAPITALE : {houses} maisons, {len(doors)} portes, {count} objets, {len(lamps)} lampes, {len(nodes)} modèles")

# Un plan, pour relire la ville d'un coup d'œil (« -- plan.svg »).
if "--" in sys.argv and len(sys.argv) > sys.argv.index("--") + 1:
    shapes = [f'<rect x="{min(a, c) - h * (a == c):.1f}" y="{min(b, d) - h * (b == d):.1f}" width="{abs(a - c) + 2 * h * (a == c):.1f}" height="{abs(b - d) + 2 * h * (b == d):.1f}" fill="#998"/>' for a, b, c, d, h in STREETS]
    shapes += [f'<circle cx="{x}" cy="{z}" r="{r}" fill="#998"/>' for x, z, r, _ in PLAZAS] + [f'<circle r="{WALL}" fill="none" stroke="#333" stroke-width="4"/>']
    shapes += [f'<rect x="{a:.1f}" y="{c:.1f}" width="{b - a:.1f}" height="{d - c:.1f}" fill="#46a" stroke="#fff" stroke-width=".3"/>' for a, c, b, d in taken]
    shapes += [f'<circle cx="{x:.1f}" cy="{z:.1f}" r=".7" fill="#fc0"/>' for x, z, *_ in lamps] + [f'<circle cx="{p[0]}" cy="{p[1]}" r=".8" fill="#e33"/>' for p in PLACES.values()]
    open(sys.argv[-1], "w", encoding="utf-8").write(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="-95 -95 190 190" width="1100" height="1100"><rect x="-95" y="-95" width="190" height="190" fill="#bca"/>{"".join(shapes)}</svg>')
