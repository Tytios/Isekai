"""Pose les trois villages à relever : scènes (Scenes/Town/Fallen), données (Data/Villages/Fallen) et anglais (Locale/en.po).

Les textes et les chiffres sont dans villages_morts_textes.py, les modèles viennent de blender/generer_villages_morts.py.
Usage : python Tools/generer_villages_morts.py   (le tracé des sentes est dans VillagePlan.cs : mêmes emplacements)
"""
import json
import math
import os
import random
import re
import struct
import sys

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from villages_morts_suites import NEXT  # noqa: E402
from villages_morts_textes import VILLAGES  # noqa: E402

REVIVAL = "res://Assets/Models/Generated/revival/"
NATURE = "res://Assets/Models/Generated/nature/"
LIVING, VILLAGE = "res://Assets/Models/Generated/living/", "res://Assets/Models/Generated/village/"
SCENES, DATA = "Scenes/Town/Fallen", "Data/Villages/Fallen"

# Emplacements (x, z, orientation). Repère du village : l'entrée est vers +Z ; -90 regarde l'est, 90 l'ouest, 180 la route.
SLOTS = {
    "entry": (0, 25, 180), "well": (0, -6, 0), "A": (-12.4, 14, -90), "B": (12.4, 14, 90), "C": (-15, 1, -90), "D": (15.4, 1, 90),
    "E": (-16, -12, -90), "F": (16, -12, 90), "G": (-2, -21, 180),
}
HOUSES = [(-22, 18.5, -90, "a"), (22, 18.5, 90, "b"), (-14, -22.6, 180, "b"), (11.6, -22.6, 90, "a")]  # la dernière regarde la guilde : au sud, elle donnait contre l'auberge
# Passants : (x, z, regard). 0 regarde la route.
FOLK = [(-3.4, -10.2, 60), (-1.6, -9.6, -110), (6.4, -2.4, -60), (-6.2, -1.6, 100), (-2.6, 10, 90), (-.9, 10.3, -100), (2.3, 17.6, 0), (-5.4, 6.4, 140), (6.0, 8.4, -130)]
FLORA = {
    "wood": [(REVIVAL, "tamarin_tree", 1.25, 5), (REVIVAL, "tamarin_tree_b", 1.2, 4), (NATURE, "pine_a", None, 0), (REVIVAL, "fanjan", 1, 5), (REVIVAL, "calumet", 1, 5), (NATURE, "stump_a", None, 3)],
    "vale": [(REVIVAL, "letchi_tree", 1.2, 6), (REVIVAL, "vacoa", 1.1, 4), (REVIVAL, "vacoa_b", 1.1, 4), (REVIVAL, "fanjan_b", 1, 4), (REVIVAL, "calumet", 1, 3)],
    "stone": [(REVIVAL, "tamarin_tree_b", 1.05, 4), (REVIVAL, "calumet", .9, 6), (REVIVAL, "fanjan_b", .9, 3), (NATURE, "rock_a", None, 4), (NATURE, "rock_c", None, 4)],
}


def bounds(res):
    """Emprise d'un .glb, lue dans ses accesseurs."""
    data = open(os.path.join(ROOT, res[6:]), "rb").read()
    g = json.loads(data[20:20 + struct.unpack("<I", data[12:16])[0]])
    lo, hi = [1e9] * 3, [-1e9] * 3
    for node in g["nodes"]:
        if "mesh" not in node:
            continue
        t, s = node.get("translation", [0, 0, 0]), node.get("scale", [1, 1, 1])
        for part in g["meshes"][node["mesh"]]["primitives"]:
            a = g["accessors"][part["attributes"]["POSITION"]]
            for i in range(3):
                lo[i], hi[i] = min(lo[i], a["min"][i] * s[i] + t[i]), max(hi[i], a["max"][i] * s[i] + t[i])
    return lo, hi


def turned(x, z, yaw, lx, lz):
    c, s = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
    return x + lx * c + lz * s, z - lx * s + lz * c


def footprint(res, x, z, yaw, scale=1.0):
    lo, hi = bounds(res)
    pts = [turned(x, z, yaw, a * scale, b * scale) for a in (lo[0], hi[0]) for b in (lo[2], hi[2])]
    return min(p[0] for p in pts), min(p[1] for p in pts), max(p[0] for p in pts), max(p[1] for p in pts)


def quote(text):
    return '"' + text.replace("\\", "\\\\").replace('"', '\\"').replace("\n", "\\n") + '"'


class Scene:
    def __init__(self, name, root_script=False):
        self.name, self.res, self.nodes, self.count, self.script = name, {}, [], 0, root_script
        self.groups = []

    def model(self, res, x, z, yaw, group="obstacle", scale=1.0, parent=".", name=None):
        key = self.res.setdefault(res, f"m{len(self.res)}")
        label = name or f"M{self.count}"
        self.count += 1
        tag = f' groups=["{group}"]' if group else ""
        size = f"\nscale = Vector3({scale:g}, {scale:g}, {scale:g})" if scale != 1 else ""
        self.nodes.append(f'[node name="{label}" parent="{parent}"{tag} instance=ExtResource("{key}")]\nposition = Vector3({x:.2f}, 0, {z:.2f})\nrotation_degrees = Vector3(0, {yaw:g}, 0){size}\n')
        return label

    def branch(self, name):
        if name not in self.groups:
            self.groups.append(name)
            self.nodes.append(f'[node name="{name}" type="Node3D" parent="."]\n')

    def marker(self, branch, name, x, z, yaw=0, **meta):
        self.branch(branch)
        extra = "".join(f"\nmetadata/{k} = {quote(v) if isinstance(v, str) else f'{v:.1f}'}" for k, v in meta.items())
        self.nodes.append(f'[node name="{name}" type="Marker3D" parent="{branch}"]\nposition = Vector3({x:.2f}, 0, {z:.2f})\nrotation_degrees = Vector3(0, {yaw:g}, 0){extra}\n')

    def write(self, folder):
        path = f"{folder}/{self.name}.tscn"
        head = ["[gd_scene format=3]\n"]
        if self.script:
            head.append('[ext_resource type="Script" path="res://Scripts/Presentation/Town/HamletView.cs" id="script"]')
        head += [f'[ext_resource type="PackedScene" path="{r}" id="{k}"]' for r, k in self.res.items()]
        root = f'\n[node name="{self.name}" type="Node3D"]\n' + ('script = ExtResource("script")\n' if self.script else "")
        with open(os.path.join(ROOT, path), "w", encoding="utf-8", newline="\n") as f:
            f.write("\n".join(head) + "\n" + root + "\n" + "\n".join(self.nodes))
        return "res://" + path


def place(village, slot):
    x, z, yaw = SLOTS[slot]
    # Valronce est tracé en miroir : deux villages ne se ressemblent pas.
    return (-x, z, -yaw if abs(yaw) == 90 else yaw) if village["mirror"] else (x, z, yaw)


def model_of(village, work, ruin):
    base = f"{village['tag']}_{work['model']}" if work["model"] in ("inn", "guild") else work["model"]
    return f"{REVIVAL}{base}{'_ruin' if ruin else ''}.glb"


def front_of(village, work):
    """Distance entre le centre d'un lieu et l'endroit où l'on se tient, la même devant la ruine et devant le bâtiment."""
    return max(-bounds(model_of(village, work, r))[0][2] for r in (True, False)) + 1.0


def work_scene(village, work, ruin):
    x, z, yaw = place(village, work["slot"])
    res = model_of(village, work, ruin)
    scene = Scene(work["id"] + ("_open" if ruin else "_done"))
    # Une porte de village se traverse : son obstacle serait en plein milieu du chemin.
    entry, well = work["slot"] == "entry", work["slot"] == "well"
    if entry and ruin:
        x, yaw = (4.9 if not village["mirror"] else -4.9), 180 - 65
    scene.model(res, x, z, yaw, None if entry else "obstacle_round" if well else "obstacle", name="M0")
    front = front_of(village, work)
    at = (3.2 if not village["mirror"] else -3.2, z - 3.4) if entry else (0, z + 3.0) if well else turned(x, z, yaw, 0, -front)
    prompt = "voir ce qu’il faudrait" if ruin else work["ask"][0] if work["ask"] else "boire une gorgée" if well else "regarder"
    if work["guild"] and not ruin:
        scene.marker("Interactions", "hall", *at, kind="Enter", prompt="entrer dans la guilde", model="M0")
        scene.marker("Places", "hall_door", *at)
    else:
        scene.marker("Interactions", work["id"], *at, kind="Work", prompt=prompt, model="M0")
    if not ruin and not work["guild"]:
        # L'habitant du lieu se tient à côté de la porte, tourné vers qui arrive.
        side = turned(x, z, yaw, 2.2, -front - .2)
        dx, dz = -math.sin(math.radians(yaw)), -math.cos(math.radians(yaw))
        scene.marker("Places", "by_" + work["id"], *side, yaw=math.degrees(math.atan2(dx, dz)))
        if work["model"] in ("inn", "forge", "market", "still"):
            scene.marker("Lamps", "Lamp0", *turned(x, z, yaw, -3.4, -front + .2), kind="Post")
    return scene.write(SCENES)


def life_scene(village, stage):
    scene = Scene(f"{village['id']}_life_{stage}")
    m = -1 if village["mirror"] else 1
    for i, (x, z, yaw, kind) in enumerate(HOUSES):
        whole = stage > i
        x, yaw = x * m, yaw * m if abs(yaw) == 90 else yaw
        scene.model(f"{REVIVAL}{village['tag']}_{kind}{'' if whole else '_ruin'}.glb", x, z, yaw)
    fence = "fence_kept" if stage >= 3 else "fence_broken"
    for x, z, yaw in ((-7.5, 19.8, 8), (7.8, 19.6, -6), (-7.6, 7.2, 90), (8.2, 7, 90)):
        scene.model(f"{REVIVAL}{fence}.glb", x, z, yaw)
    if stage < 2:
        scene.model(REVIVAL + "cart_broken.glb", -5.9 * m, 12.6, 35)  # entre la clôture et la maison, sans toucher l’une ni l’autre
    else:
        scene.model(REVIVAL + "laundry.glb", -19.4 * m, 24.2, 12, None)
    if stage >= 3:
        scene.model(REVIVAL + "laundry.glb", 20.6 * m, 24.6, -10, None)
    for i, (x, z) in enumerate([(-4.3, .8), (4.5, 20), (-4.5, 16.4), (7.4, -11.4), (-8.4, -10), (4.3, 10.4), (-8.2, -16.5), (8.6, -17)][:2 * stage]):
        scene.marker("Lamps", f"Lamp{i}", x * m, z, 0, kind="Post")
    return scene.write(SCENES)


def base_scene(village, blocked):
    scene = Scene(village["id"], root_script=True)
    m = -1 if village["mirror"] else 1
    scene.branch("Buildings")
    scene.model(REVIVAL + "notice.glb", 4.7 * m, 3.4, 180 - 45 * m, "obstacle_round", parent="Buildings", name="Notice")
    rng = random.Random(village["id"])
    grown = []
    for folder, name, scale, count in FLORA[village["tag"]]:
        res = f"{folder}{name}.glb"
        for _ in range(count):
            for _ in range(300):
                x, z, yaw = rng.uniform(-26, 26), rng.uniform(-26, 26), rng.uniform(0, 360)
                size = (scale or 2.2) * rng.uniform(.88, 1.12)
                r = 1.7 if folder == REVIVAL else 1.3
                clear = abs(x) > 6 or z < -15 and abs(x) > 5
                if clear and math.hypot(x, z + 6) > 12 and all(not (b[0] - r < x < b[2] + r and b[1] - r < z < b[3] + r) for b in blocked) and all(math.hypot(x - g[0], z - g[1]) > 2.7 for g in grown):
                    grown.append((x, z))
                    scene.model(res, x, z, yaw, "obstacle_tree" if folder == REVIVAL else "obstacle_round", size, "Buildings")
                    break
    scene.marker("Places", "square", -3.4 * m, -3.2)
    scene.marker("Places", "notice", 3.4 * m, 5.2, yaw=(150 if m > 0 else -150))
    for i, (x, z, _, _) in enumerate(HOUSES[:3]):
        scene.marker("Places", f"home_{i + 1}", x * m * .8, z * .8)
    for i, (x, z, yaw) in enumerate(FOLK):
        scene.marker("Places", f"folk_{i + 1}", x * m, z, yaw=yaw * m)
    scene.marker("Interactions", "notice", 3.6 * m, 4.5, kind="Work", prompt="lire les demandes clouées", model="Buildings/Notice")
    scene.branch("Lamps")
    scene.nodes.append('[node name="HeroStart" type="Marker3D" parent="."]\nposition = Vector3(0, 0, 18.5)\n')
    return scene.write(SCENES)


def coach_scene(id, side, x=9.0, z=23.4, front=0.0):
    """L'arrêt de la carriole, juste après l'entrée : elle attend le nez vers l'allée. « side » : le côté de l'allée."""
    scene = Scene(f"coach_{id}")
    yaw = 90 * side
    x -= front
    scene.model(VILLAGE + "cart.glb", x * side, z, yaw, "obstacle", name="CoachCart")
    for lx, lz in ((.8, 1.05), (-.8, 1.05), (.8, -.95), (-.8, -.95)):
        wx, wz = turned(x * side, z, yaw, lx, lz)
        scene.nodes.append(scene_wheel(scene, wx, wz, yaw))
    for place, px, pz, look in (("coach_horse", x - 3, z, -90 * side), ("coach_driver", x - 4.9, z - 1.5, -125 * side)):
        scene.branch("Places")
        scene.nodes.append(f'[node name="{place}" type="Marker3D" parent="Places"]\nposition = Vector3({px * side:.2f}, 0, {pz:.2f})\nmetadata/yaw = {look:.1f}\n')
    scene.marker("Interactions", "coach", (x - 6.2) * side, z - .6, kind="Coach", prompt="prendre la carriole", model="CoachCart")
    return scene.write("Scenes/Town/Living")


def scene_wheel(scene, x, z, yaw):
    key = scene.res.setdefault(VILLAGE + "cart_wheel.glb", f"m{len(scene.res)}")
    scene.count += 1
    return f'[node name="W{scene.count}" parent="." instance=ExtResource("{key}")]\nposition = Vector3({x:.3f}, 0.42, {z:.3f})\nrotation_degrees = Vector3(0, {yaw:g}, 0)\n'


def feast_scene(village, feast):
    """La fête du village, autour de la place : la même à chaque saison, elle est à eux."""
    scene = Scene(f"{village['id']}_feast")
    m = -1 if village["mirror"] else 1
    cx, cz, ring = -4.6, 4.7, 2.3
    scene.model(f"{LIVING}{feast['center']}.glb", cx * m, cz, 0, "obstacle_round", name="M0")
    scene.model(LIVING + "feast_stage.glb", 8.4 * m, -5.0, 90 * m, None, name="M1")
    for name, x, z in (("M2", 7.8, .4), ("M3", -8.8, -2.6)):
        scene.model(LIVING + "feast_table.glb", x * m, z, 0, name=name)
    scene.model(f"{LIVING}{feast['target']}.glb", -8.2 * m, -7.0, -128 * m, name="M4")
    scene.model(VILLAGE + "cart.glb", 6.3 * m, -9.3, 60 * m, name="M5")
    for z in (9.8, 18.2):
        scene.model(f"{LIVING}{feast['bunting']}.glb", 0, z, 0, None)
    seats = []
    for i in range(9):
        a = math.tau * i / 9
        seats.append((cx + ring * math.sin(a), cz + ring * math.cos(a), math.degrees(a) + 180))
    for x, z in ((7.8, .4), (-8.8, -2.6)):
        seats += [(x - 1.1, z - 1.7, 0), (x + 1.2, z - 1.7, 0), (x, z + 1.65, 180)]
    seats += [(5.6, -4.1, 90), (5.6, -6.0, 90)]
    for i, (x, z, yaw) in enumerate(seats):
        scene.branch("Places")
        yaw = (yaw * m + 180) % 360 - 180
        scene.nodes.append(f'[node name="feast_{i}" type="Marker3D" parent="Places"]\nposition = Vector3({x * m:.2f}, 0, {z:.2f})\nmetadata/yaw = {yaw:.1f}\nmetadata/seat = true\n')
    scene.nodes.append(f'[node name="feast_stage" type="Marker3D" parent="Places"]\nposition = Vector3({8.4 * m:.2f}, 0.42, -5.00)\nmetadata/yaw = {-90.0 * m:.1f}\n')
    scene.nodes.append(f'[node name="feast_stall" type="Marker3D" parent="Places"]\nposition = Vector3({4.5 * m:.2f}, 0, -8.60)\nmetadata/yaw = {-50.0 * m:.1f}\n')
    scene.marker("Interactions", "Fair", -5.6 * m, -4.9, kind="Fair", prompt="jouer au jeu de la fête", model="M4")
    scene.marker("Interactions", "BanquetEast", 5.2 * m, .9, kind="Banquet", prompt="t’asseoir à la grande table", model="M2")
    scene.marker("Interactions", "BanquetWest", -6.2 * m, -1.8, kind="Banquet", prompt="t’asseoir à la grande table", model="M3")
    for i, (x, z) in enumerate(((6.4, -7.2), (-6.6, -8.4), (-1.6, 7.6))):
        scene.marker("Lamps", f"Lamp{i}", x * m, z, kind="Torch")
    return scene.write(SCENES)


def feast_resource(village, feast, scene):
    where = f"Fallen/{village['id']}_feast"
    d = feast["dish"]
    dish = Resource("MealResource", "MealResource").write(f"{DATA}/{d['id']}.tres", f"""Id = "{d['id']}"
Name = {fr(d['name'], where)}
Description = {fr(d['text'], where)}
Price = {d['price']}
{d['stats']}
""")
    r = Resource("FestivalResource", "FestivalResource")
    crowd = [r.use("Resource", f"res://Data/Taverns/Locals/{c}.tres") for c in ("ancien", "bucheron", "fileuse", "mineur", "mineur_roux", "mineuse", "mineuse_brune", "paysan", "paysanne")]
    tunes = [r.use("AudioStream", f"res://Assets/Music/{t}.ogg") for t in ("feast_fiddles", "feast_round", "lute_suonatore")]
    dishes = [r.use("Resource", dish), r.use("Resource", "res://Data/Festivals/feast_grilled_fish.tres")]
    return r.write(f"{DATA}/{village['id']}_feast.tres", f"""Scene = {r.use("PackedScene", scene)}
EverySeason = true
Merchant = {r.use("Resource", "res://Data/Villagers/feast_merchant.tres")}
Musician = {r.use("Resource", "res://Data/Villagers/feast_musician.tres")}
Name = {fr(feast['name'], where)}
Coming = {many(feast['coming'], where)}
Hello = {many(feast['hello'], where)}
Dishes = [{", ".join(dishes)}]
MerchantHello = {fr(feast['merchant'], where)}
Goods = {counts(feast['goods'])}
Tunes = [{", ".join(tunes)}]
GameName = {fr(feast['game'], where)}
GameText = {fr(feast['gametext'], where)}
GameSpeed = {feast['speed']}
GameAcross = {feast['across']}
GameDown = {feast['down']}
Prize = "{feast['prize']}"
Champion = {quote(feast['champion'])}
Crowd = [{", ".join(crowd)}]
""")


def favour(r, village, f):
    """Une petite suite de services : à chaque étape, quelque chose à trouver ou une chasse."""
    where = f"Fallen/{f['id']}"
    steps = []
    for i, s in enumerate(f["steps"]):
        body = f"Ask = {fr(s['ask'], where)}\nThanks = {fr(s['thanks'], where)}\nMaterials = {counts(s['mats'])}\nGifts = {counts(s['gifts'])}\nRewardXp = {s['xp'] * 2}\n"
        if s["prey"]:
            body += f'Prey = {r.use("Resource", f"res://Data/Monsters/{s["prey"][0]}.tres")}\nKills = {s["prey"][1]}\n'
        steps.append(r.sub(f"{f['id']}_{i}", "FavourStepResource", body))
    return r.sub(f["id"], "FavourResource", f"""Id = "{f['id']}"
Who = "{f['who']}"
Title = {fr(f['title'], where)}
Steps = [{", ".join(steps)}]
After = {many(f['after'], where)}
GivesBed = {"true" if f.get('bed') else "false"}
""")


ENGLISH = {}


def many(pairs, where):
    return "PackedStringArray(" + ", ".join(fr(p, where) for p in pairs) + ")"


def fr(pair, where):
    ENGLISH[pair[0]] = (pair[1], where)
    return quote(pair[0])


class Resource:
    def __init__(self, kind, script):
        self.kind, self.ext, self.subs = kind, {}, []
        self.script = self.use("Script", f"res://Scripts/Data/{script}.cs")

    def use(self, kind, path):
        return f'ExtResource("{self.ext.setdefault((kind, path), f"r{len(self.ext)}")}")'

    def sub(self, id, script, body):
        self.subs.append(f'[sub_resource type="Resource" id="{id}"]\nscript = {self.use("Script", f"res://Scripts/Data/{script}.cs")}\n{body}')
        return f'SubResource("{id}")'

    def visual(self, id, model, scale, idle="Idle_Hips"):
        return self.sub(id, "UnitVisualResource", f'''Model = {self.use("PackedScene", f"res://Assets/Models/Generated/characters/{model}.glb")}
Scale = {scale}
AnimationSources = [{self.use("PackedScene", "res://Assets/Models/Generated/characters/personnages_animations.glb")}]
IdleAnimation = "{idle}"
IdleVariants = PackedStringArray("Idle_Crossed", "Idle_Calm")
WalkAnimation = "Gait_Walk"
WalkPace = 1.29
HitAnimation = "Hit_A"
HitLeftAnimation = "Hit_B"
HitRightAnimation = "Hit_C"
HitHeavyAnimation = "Hit_Heavy"
DeathAnimation = "Death_A"
DeathVariants = PackedStringArray("Death_C")
DeathHeavyAnimation = "Death_B"
LabelHeight = 2.2
''')

    def write(self, path, body):
        head = [f'[gd_resource type="Resource" script_class="{self.kind}" format=3]\n']
        head += [f'[ext_resource type="{kind}" path="{p}" id="{k}"]' for (kind, p), k in self.ext.items()]
        with open(os.path.join(ROOT, path), "w", encoding="utf-8", newline="\n") as f:
            f.write("\n".join(head) + "\n\n" + "\n".join(self.subs) + f"\n[resource]\nscript = {self.script}\n{body}")
        return "res://" + path


def words(items):
    return "PackedStringArray(" + ", ".join(quote(i) for i in items) + ")"


def counts(items):
    return "{\n" + ",\n".join(f'"{k}": {v}' for k, v in items.items()) + "\n}"


ROLE_ACTS = {}


def villager(village, who):
    r = Resource("VillagerResource", "VillagerResource")
    where = f"Fallen/{who['id']}"
    r.visual("visual", who["model"], who["scale"], "Desk_Write" if who.get("post") else "Idle_Hips")
    inn = who.get("service", ("", 0))[1] == 2
    hours = [(0, "dort", "bed"), (6 if inn else 7, who["activity"], who["place"])]
    if who.get("post"):
        hours = [(0, who["activity"], "guild")]
    elif not inn:
        hours += [(12, "prend l’air sur la place", "square"), (14, who["activity"], who["place"]), (21, "dort", "bed")]
    schedule = [r.sub(f"s{i}", "ScheduleEntryResource", f"FromHour = {h}\nActivity = {quote(a)}\nPlace = {quote(p)}\n") for i, (h, a, p) in enumerate(hours)]
    lines = [r.sub(f"l{i}", "DialogueLineResource", f"Text = {fr(line, where)}\nMinRank = 0\nMaxRank = 99\nWhen = 0\n") for i, line in enumerate(who["lines"])]
    body = f'''Id = "{who['id']}"
Name = {quote(who['name'])}
Role = {fr(who['role'], where)}
ServiceLabel = {quote(who.get('service', ('', 0))[0])}
ServiceTab = {who.get('service', ('', 0))[1]}
Post = "{who.get('post', '')}"
Visual = SubResource("visual")
Schedule = [{", ".join(schedule)}]
Lines = [{", ".join(lines)}]
NeedsWork = "{who['needs']}"
'''
    memories = NEXT[village["id"]]["memories"].get(who["id"], [])
    if memories:
        subs = [r.sub(f"m{i}", "DialogueLineResource", f'Text = {fr(text, where)}\nAfterWork = "{work}"\n') for i, (work, text) in enumerate(memories)]
        body += f"Memories = [{', '.join(subs)}]\n"
    if who.get("wares"):
        body += f"Wares = {words(who['wares'])}\n"
    if who.get("everything"):
        body += "SellsEverythingElse = true\n"
    if who.get("hint"):
        body += f"TradeHint = {fr(who['hint'], where)}\n"
    if who.get("mends"):
        body += f"Mends = {who['mends']}\nMendsLine = {fr(who['mendsline'], where)}\n"
    return r.write(f"{DATA}/{who['id']}.tres", body)


def build(village):
    r = Resource("VillageResource", "VillageResource")
    where = f"Fallen/{village['id']}"
    open_scenes = {w["id"]: work_scene(village, w, True) for w in village["works"]}
    done_scenes = {w["id"]: work_scene(village, w, False) for w in village["works"]}
    lives = [life_scene(village, s) for s in range(5)]
    blocked = []
    for w in village["works"]:
        x, z, yaw = place(village, w["slot"])
        blocked += [footprint(model_of(village, w, k), x, z, yaw) for k in (True, False)]
        # Aucun arbre devant une porte.
        door = turned(x, z, yaw, 0, -front_of(village, w))
        blocked.append((door[0] - 2.6, door[1] - 2.6, door[0] + 2.6, door[1] + 2.6))
    m = -1 if village["mirror"] else 1
    blocked += [footprint(f"{REVIVAL}{village['tag']}_{k}_ruin.glb", x * m, z, yaw * m if abs(yaw) == 90 else yaw) for x, z, yaw, k in HOUSES]
    blocked += [(x * m - 1.2, z - 1.2, x * m + 1.2, z + 1.2) for x, z, _ in FOLK] + [(-11, 5.5, 11, 24)]
    scene = base_scene(village, blocked)
    works = []
    for w in village["works"]:
        body = f'''Id = "{w['id']}"
Name = {fr(w['name'], where)}
Pitch = {fr(w['pitch'], where)}
Before = {fr(w['before'], where)}
During = {fr(w['during'], where)}
Thanks = {fr(w['thanks'], where)}
Author = {quote(w['author'][0])}
Materials = {counts(w['mats'])}
Days = 0
NeedsDone = {w['needs']}
RewardXp = {w['xp'] * 2}
OpenScene = {r.use("PackedScene", open_scenes[w['id']])}
DoneScene = {r.use("PackedScene", done_scenes[w['id']])}
'''
        if w["prey"]:
            body += f'Prey = {r.use("Resource", f"res://Data/Monsters/{w["prey"][0]}.tres")}\nKills = {w["prey"][1]}\n'
        if w["gifts"]:
            body += f"Gifts = {counts(w['gifts'])}\n"
        if w["guild"]:
            body += "OpensGuild = true\n"
        if w["daily"]:
            d = w["daily"]
            body += (f"DailyItems = {counts(d['items'])}\n" if "items" in d else "") + (f"DailyStamina = {d['stamina']}\n" if "stamina" in d else "")
            body += f"DailyText = {fr(d['text'], where)}\nDailyDone = {fr(d['done'], where)}\n"
        if w["ask"]:
            fr(w["ask"], where)
        works.append(r.sub("work_" + w["id"], "VillageWorkResource", body))
    people = [r.use("Resource", villager(village, p)) for p in village["people"]]
    folk = [r.visual(f"folk{i}", name, .69 + (i % 3) * .015, "Idle_Calm" if i % 2 else "Idle_Hips") for i, name in enumerate(village["folk"])]
    items = [r.use("Resource", f"res://Data/Items/{i}.tres") for i in village["items"]]
    weapons = [r.use("Resource", f"res://Data/Weapons/{i}.tres") for i in village["weapons"]]
    scenes = [r.use("PackedScene", s) for s in lives]
    more = NEXT[village["id"]]
    trade, feast = more["trade"], more["feast"]
    coach = coach_scene(village["id"], more["coach"])
    party = feast_resource(village, feast, feast_scene(village, feast))
    favours = [favour(r, village, f) for f in more["favours"]]
    return r.write(f"{DATA}/{village['id']}.tres", f'''Look = "village"
Id = "{village['id']}"
Scene = {r.use("PackedScene", scene)}
Layout = {village['layout']}
Name = {quote(village['name'])}
Cell = Vector2i({village['cell'][0]}, {village['cell'][1]})
SafeRadius = 2
InnPrice = {village['inn']}
IsFallen = true
RoadFrom = "{village['road']}"
Hearsay = {fr(village['hearsay'], where)}
Stock = [{", ".join(items)}]
WeaponStock = [{", ".join(weapons)}]
Counter = {r.use("Resource", "res://Data/Villages/counter_talk.tres")}
Villagers = [{", ".join(people)}]
WorksHello = {fr(village['hello'], where)}
Works = [{", ".join(works)}]
LifeScenes = [{", ".join(scenes)}]
Folk = [{", ".join(folk)}]
CoachScene = {r.use("PackedScene", coach)}
Favours = [{", ".join(favours)}]
FeastDay = {feast['day']}
Festivals = [{r.use("Resource", party)}]
Flows = {counts(trade['flows'])}
Reserve = {counts(trade['reserve'])}
LocalPrices = {counts(trade['local'])}
''')


ACTIVITIES = {
    "relit les papiers de la porte": "rereads the papers on the door", "cherche par quoi commencer": "wonders where to begin", "règle la lame pour la dixième fois": "sets the blade for the tenth time",
    "marie les fleurs de vanille une à une": "weds the vanilla flowers one by one", "remet le foyer en chauffe": "gets the hearth hot again", "secoue des draps devant l’auberge": "shakes out sheets in front of the inn",
    "tresse le vacoa, les yeux ailleurs": "weaves vacoa without looking", "tient le comptoir de la guilde": None, "refait l’inventaire de ce qui manque": "goes over the list of what’s missing", "souffle entre deux seaux": "gets their breath back between two buckets",
    "écoute couler le canal": "listens to the channel flow", "parle aux jeunes letchis": "talks to the young lychee trees", "surveille le feu sous la cuve": "watches the fire under the vat", "balaie devant l’auberge": "sweeps in front of the inn",
    "crie des prix à personne": "shouts prices at nobody", "grave une demande de plus": "carves one more request", "regarde l’horizon, la main en visière": "watches the horizon, hand shading their eyes", "fend un bloc, et rit": "splits a block, and laughs",
    "redresse un plant d’un demi-doigt": "straightens a plant by half a finger", "siffle faux en battant le fer": "whistles off-key while hammering", "pose un bol de plus sur le rebord": "sets one more bowl on the ledge", "retient ses bâches d’une main": "holds the awnings down with one hand",
    "prend l’air sur la place": None, "voir ce qu’il faudrait": "see what it would take", "boire une gorgée": "take a sip", "lire les demandes clouées": "read the nailed-up requests",
}


def translate():
    """Écrit l'anglais des villages dans une partie à eux de Locale/en.po (refaite à chaque fois)."""
    path = os.path.join(ROOT, "Locale", "en.po")
    text = open(path, encoding="utf-8").read()
    text = re.sub(r"\n# ── Villages à relever ──.*?# ── fin des villages à relever ──\n", "", text, flags=re.S)
    for a, b in ACTIVITIES.items():
        if b:
            ENGLISH[a] = (b, "Fallen/activités")
    known = set(re.findall(r'^msgid (".*")$', text, flags=re.M))
    out = ["\n# ── Villages à relever ── (écrit par Tools/generer_villages_morts.py)"]
    for a, (b, where) in ENGLISH.items():
        if quote(a) not in known and a != b:
            out.append(f"\n#: {where}\nmsgid {quote(a)}\nmsgstr {quote(b)}")
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text.rstrip("\n") + "\n" + "\n".join(out) + "\n# ── fin des villages à relever ──\n")
    return len(out) - 1


if __name__ == "__main__":
    for folder in (SCENES, DATA):
        os.makedirs(os.path.join(ROOT, folder), exist_ok=True)
    for v in VILLAGES:
        print(build(v))
    # Les autres villages ont leur arrêt aussi ; leur décor, lui, est fait ailleurs.
    coach_scene("croisee", 1)
    coach_scene("combegrise", 1)
    coach_scene("capital", -1, x=10.5, z=77.6)
    print(translate(), "textes en anglais")
