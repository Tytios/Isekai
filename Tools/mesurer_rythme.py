"""Une partie moyenne, estimée heure par heure à partir des vraies données (contrats, donjons, niveaux, histoires).

Ce n'est pas un joueur : c'est un calcul. Il sert à repérer les longs moments où rien de neuf n'arrive, et à voir quand chaque donjon s'ouvre.
Les durées viennent des journaux de partie de l'auteur (fin décembre 2026) : un combat dure un peu plus d'une minute et prend un quart du temps.
    python Tools/mesurer_rythme.py [heures]
"""
import glob
import os
import re
import sys

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
HOURS = float(sys.argv[1]) if len(sys.argv) > 1 else 12
FIGHT, WALK, ROOM = 1.15, 2.6, 1.0  # minutes : un combat, la marche entre deux combats dehors, entre deux salles
FOES, SKILL = 2.0, .8               # ennemis par combat ; part des combats gagnés du premier coup
DISCOVERY = 28                      # minutes de formation et de premiers jours


def read(path):
    with open(os.path.join(ROOT, path), encoding="utf8") as f:
        return f.read()


def number(text, key, default=0.0):
    found = re.search(rf"^{key} = (-?[\d.]+)", text, re.M)
    return float(found[1]) if found else default


def numbers(text, key):
    return [int(n) for n in re.search(rf"{key} = PackedInt32Array\(([^)]*)\)", text)[1].split(",")]


rules = read("Data/progression_rules.tres")
LEVELS = numbers(rules, "CharacterLevelThresholds")
RANKS = numbers(read("Data/Villages/first_village.tres"), "RankThresholds")
BELOW = [.8, .55, .35, .2, .1, .05]
quests = []
for path in sorted(glob.glob(os.path.join(ROOT, "Data", "Quests", "*.tres"))):
    q = read(os.path.relpath(path, ROOT))
    # Une bête se cherche avec deux niveaux de retard au plus : au-delà, on y laisse sa peau.
    foe = re.search(r'path="res://(Data/Monsters/[^"]+)"', q)
    items = re.search(r'path="res://(Data/Items/[^"]+)"', q)
    quests.append(dict(foe=int(number(read(foe[1]), "Level", 1)) if foe else 0, item=items and items[1], id=os.path.basename(path)[:-5], kind=int(number(q, "Kind")), rank=int(number(q, "MinRank")), xp=number(q, "RewardXp"), points=number(q, "RankPoints"), once="Once = true" in q))
dungeons = sorted((int(number(d, "Level")), int(number(d, "Rooms", 3)), re.search(r'^Id = "(.*)"', d, re.M)[1]) for d in (read(os.path.relpath(p, ROOT)) for p in glob.glob(os.path.join(ROOT, "Data", "Dungeons", "*.tres"))) if "Rooms" in d)

clock, xp, points, rank, rank_quests, done, news, times = float(DISCOVERY), 250.0, 0.0, 0, 0, {}, [(0, "formation"), (DISCOVERY, "premiers contrats")], {}
floors = {name: 0 for _, _, name in dungeons}


def level():
    return 1 + sum(xp >= t for t in LEVELS)


def fight(foe):
    """L'expérience d'un combat contre des ennemis de ce niveau."""
    gap = foe - level()
    return FOES * foe * 15 * (min(1.5, 1 + gap * .25) if gap >= 0 else BELOW[min(-gap, len(BELOW)) - 1])


def tell(text):
    news.append((clock, text))


seen, beaten = level(), []
while clock < HOURS * 60:
    before = level()
    # Un donjon ou un étage se tente à son niveau : les mesures de combat donnent alors deux combats gagnés sur trois.
    ready = [d for d in dungeons if d[0] + floors[d[2]] <= level() and floors[d[2]] < 4]
    fresh = sorted((q for q in quests if q["rank"] <= rank + 1 and q["foe"] <= level() + 2 and q["id"] not in done), key=lambda q: (q["rank"], -q["kind"]))
    if ready:
        place, rooms, name = ready[-1]
        floors[name] += 1
        fights = rooms if floors[name] == 1 else 3
        clock += 8 + fights * (FIGHT * 1.3 / SKILL + ROOM)
        xp += sum(fight(place + floors[name]) for _ in range(fights))
        tell(f"donjon {name}" + (f", étage {floors[name] - 1}" if floors[name] > 1 else ""))
        if floors[name] == 1:
            beaten.append(name)
        if name == "garnison" and floors[name] == 2:
            clock += 10
            tell("fin du chapitre")
    else:
        # Une sortie : deux annonces à la fois ; les neuves d'abord, sinon on en reprend une déjà faite.
        pair = fresh[:2] or [min((q for q in quests if not q["once"] and q["rank"] <= rank and q["foe"] <= level() + 2), key=lambda q: done.get(q["id"], 0) - q["rank"] * .5)]
        for q in pair:
            hunts = {6: 1, 1: 1}.get(q["kind"], 2)
            clock += 4 + hunts * (FIGHT / SKILL + WALK) + (5 if q["kind"] == 6 else 0)
            xp += q["xp"] + sum(fight(q["foe"] or level()) for _ in range(hunts))
            points += q["points"]
            rank_quests += 1
            if q["id"] not in done:
                tell(("enquête " if q["kind"] == 6 else "contrat ") + q["id"])
            done[q["id"]] = done.get(q["id"], 0) + 1
        if rank < 6 and points >= RANKS[rank + (0 if len(RANKS) == 6 else 1)] and rank_quests >= 5:
            clock += 12
            rank, rank_quests = rank + 1, 0
            tell("rang " + "FEDCBAS"[rank])
    if level() > before:
        times[level()] = clock / 60
        tell(f"niveau {level()}")

print("NIVEAUX  " + "  ".join(f"{n}: {t:.1f} h" for n, t in times.items()))
print("DONJONS  " + "  ".join(f"{t[7:]}: {c / 60:.1f} h" for c, t in news if t.startswith("donjon") and "étage" not in t))
print("CHAPITRE " + "  ".join(f"{t}: {c / 60:.1f} h" for c, t in news if "chapitre" in t))
print("RANGS    " + "  ".join(f"{t[5:]}: {c / 60:.1f} h" for c, t in news if t.startswith("rang")))
print("ENQUÊTES " + "  ".join(f"{t[8:]}: {c / 60:.1f} h" for c, t in news if t.startswith("enquête")))
print("DONJONS VIDÉS JUSQU'AU FOND " + ", ".join(n for n, f in floors.items() if f == 4))
print("HISTOIRES ET CONTRATS JAMAIS PRIS " + ", ".join(q["id"] for q in quests if q["id"] not in done))
for hour in range(int(HOURS)):
    print(f"heure {hour + 1:2} : {sum(hour * 60 <= c < (hour + 1) * 60 for c, _ in news):2} nouveautés, dont {sum(hour * 60 <= c < (hour + 1) * 60 and t.startswith('contrat') for c, t in news)} contrats jamais vus")
holes = sorted(((b[0] - a[0], a[0], b[1]) for a, b in zip(news, news[1:] + [(HOURS * 60, "fin de la mesure")])), reverse=True)[:4]
print("PLUS LONGS MOMENTS SANS RIEN DE NEUF " + "  ".join(f"{gap:.0f} min à {start / 60:.1f} h (avant : {what})" for gap, start, what in holes))
