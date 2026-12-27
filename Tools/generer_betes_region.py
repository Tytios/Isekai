"""Bêtes propres à chaque région et grandes bêtes rares (Docs/notes-de-conception.md §9.3 et §9.4).

Écrit les cartes, les espèces, les pièces uniques et les pistes (Data/Cards, Data/Monsters/Regions, Data/Items, Data/Greats), les
inscrit au catalogue, et pose l'anglais dans sa partie de Locale/en.po. À relancer après toute modification d'ici ; ne pas
éditer les fichiers produits. Usage : python Tools/generer_betes_region.py
Textes : (français, anglais).
"""
import os
import re

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ENGLISH = {}  # français -> anglais


def say(pair):
    ENGLISH[pair[0]] = pair[1]
    return pair[0]


def quote(text):
    return '"' + text.replace("\\", "\\\\").replace('"', '\\"').replace("\n", "\\n") + '"'


def write(path, kind, script, fields, subs=()):
    """Une ressource : les valeurs « res:… » deviennent des liens, les listes de (script, champs) des sous-ressources."""
    links, body = {}, []

    def link(target, type_):
        return f'ExtResource("{links.setdefault((target, type_), "r" + str(len(links)))}")'

    def value(v):
        if isinstance(v, bool):
            return "true" if v else "false"
        if isinstance(v, (int, float)):
            return str(v)
        if isinstance(v, list):
            return "[" + ", ".join(value(x) for x in v) + "]"
        if isinstance(v, tuple):
            name = f"s{len(body)}"
            body.append(None)
            index = len(body) - 1
            lines = [f'[sub_resource type="Resource" id="{name}"]', f'script = {link(v[0], "Script")}'] + [f"{k} = {value(x)}" for k, x in v[1].items()]
            body[index] = "\n".join(lines)
            return f'SubResource("{name}")'
        if v.startswith("res:"):
            type_, target = v[4:].split("|")
            return link(target, type_)
        if v.startswith("raw:"):
            return v[4:]
        return quote(v)

    main = [f'script = {link(script, "Script")}'] + [f"{k} = {value(v)}" for k, v in fields.items()]
    head = [f'[ext_resource type="{t}" path="res://{p}" id="{i}"]' for (p, t), i in links.items()]
    text = f'[gd_resource type="Resource" script_class="{kind}" format=3]\n\n' + "\n".join(head) + "\n\n" + "".join(b + "\n\n" for b in body) + "[resource]\n" + "\n".join(main) + "\n"
    path = os.path.join(ROOT, *path.split("/"))
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


D = "Scripts/Data/"
effect = lambda name, **k: (D + name + "EffectResource.cs", k)
hit = lambda n: effect("Damage", Amount=n)
arc = lambda n: effect("AreaDamage", Amount=n, Shape=2, Radius=1)
burst = lambda n: effect("AreaDamage", Amount=n, Shape=1, Radius=1)
push = lambda n: effect("Push", Distance=n)
status = lambda s, n=1: effect("AddStatusCard", StatusCard=f"res:Resource|Data/Cards/status_{s}.tres", Destination=0, Count=n)
WEB, BRAMBLE, AMBER, RUBBLE = 3, 5, 6, 4
ground = lambda kind, r=0: effect("Ground", Kind=kind, Radius=r)
heal = lambda n: effect("Heal", Amount=n)
block = lambda n: effect("Block", Amount=n)
current = lambda n: effect("Current", Amount=n)

# carte : (nom, texte, coût, portée min, portée max, effets, geste, bruit, image si ce n'est pas la sienne)
SELF = (0, 0)
CARDS = {
    "stump_gore": (("Coup de souche", "Stump Gore"), ("{dmg} dégâts au contact.", "{dmg} damage in melee."), 5, (1, 1), [hit(7)], "Gore", 7),
    "stump_charge": (("Ruée de la souche", "Stump Rush"), ("Fonce sur sa proie à 2 à 5 cases : {dmg} dégâts, et repousse de {push} cases.", "Barrels into its prey from 2 to 5 tiles away: {dmg} damage, and pushes back {push} tiles."), 6, (2, 5), [hit(6), push(2)], "Charge", 7),
    "bramble_lash": (("Coup d’épines", "Thorn Lash"), ("{dmg} dégâts, jusqu’à 2 cases.", "{dmg} damage, up to 2 tiles."), 4, (1, 2), [hit(5)], "Attack", 7),
    "bramble_bind": (("Ronces rampantes", "Creeping Brambles"), ("Jusqu’à 4 cases : {dmg} dégâts, et des ronces poussent sous la cible et autour. On s’y empêtre, mais elles brûlent bien.", "Up to 4 tiles: {dmg} damage, and brambles grow under the target and around it. They snag, but they burn nicely."), 5, (1, 4), [hit(2), ground(BRAMBLE, 1)], "Coil", 1),
    "honey_claw": (("Patte poisseuse", "Sticky Paw"), ("{dmg} dégâts au contact.", "{dmg} damage in melee."), 5, (1, 1), [hit(11)], "Claw", 7),
    "honey_slap": (("Gifle au miel", "Honey Slap"), ("{dmg} dégâts au contact, et colle au sol : impose Toile.", "{dmg} damage in melee, and sticks you to the ground: inflicts Web."), 6, (1, 1), [hit(8), status("web")], "Maul", 7),
    "honey_feast": (("Lichée de miel", "Lick of Honey"), ("Plonge le museau dans ses ruches : rend {heal} PV.", "Buries its snout in its own hives: restores {heal} HP."), 5, SELF, [heal(9)], "Bite", 0),
    "hornet_sting": (("Aiguillon", "Sting"), ("{dmg} dégâts au contact et impose le statut Venin.", "{dmg} damage in melee and inflicts Venom."), 5, (1, 1), [hit(4), status("venom")], "Attack", 7),
    "hornet_dart": (("Dard perdu", "Stray Dart"), ("Jusqu’à 4 cases : {dmg} dégâts.", "Up to 4 tiles: {dmg} damage."), 4, (2, 4), [hit(4)], "Spit", 11),
    "ram_butt": (("Coup de cornes", "Horn Butt"), ("{dmg} dégâts au contact. Repousse de {push} case.", "{dmg} damage in melee. Pushes back {push} tile."), 5, (1, 1), [hit(8), push(1)], "Gore", 1),
    "ram_charge": (("Éboulement", "Rockslide"), ("Dévale à 2 à 6 cases : {dmg} dégâts, et repousse de {push} cases. Mieux vaut ne pas avoir de mur dans le dos.", "Thunders down from 2 to 6 tiles away: {dmg} damage, and pushes back {push} tiles. Best not have a wall behind you."), 7, (2, 6), [hit(8), push(3)], "Charge", 1),
    "beetle_horn": (("Corne chargée", "Charged Horn"), ("{dmg} dégâts au contact.", "{dmg} damage in melee."), 5, (1, 1), [hit(11)], "Attack", 7),
    "beetle_spark": (("Étincelle", "Spark"), ("Jusqu’à 4 cases : {dmg} dégâts. Près de l’eau ou sous la pluie, le courant court : {current} dégâts de plus.", "Up to 4 tiles: {dmg} damage. Near water or in the rain, the current runs: {current} more damage."), 5, (1, 4), [hit(8), current(5)], "Spit", 10),
    "root_gore": (("Défenses de chêne", "Oaken Tusks"), ("{dmg} dégâts à la cible et à ses voisins au contact.", "{dmg} damage to the target and its neighbours in melee."), 5, (1, 1), [arc(9)], "Gore", 7),
    "root_charge": (("La forêt charge", "The Forest Charges"), ("Fonce à 2 à 6 cases : {dmg} dégâts, et repousse de {push} cases.", "Charges from 2 to 6 tiles away: {dmg} damage, and pushes back {push} tiles."), 7, (2, 6), [hit(9), push(3)], "Charge", 7),
    "root_snare": (("Ronces dormantes", "Sleeping Brambles"), ("Jusqu’à 5 cases : {dmg} dégâts, des ronces tout autour de la cible, et impose Entrave.", "Up to 5 tiles: {dmg} damage, brambles all around the target, and inflicts Hobble."), 5, (1, 5), [hit(4), ground(BRAMBLE, 1), status("hobble")], "Attack", 1),
    "amber_mandible": (("Pinces royales", "Royal Mandibles"), ("{dmg} dégâts au contact.", "{dmg} damage in melee."), 5, (1, 1), [hit(15)], "Attack", 7),
    "amber_lance": (("Dard de la Reine", "The Queen’s Dart"), ("Jusqu’à 5 cases : {dmg} dégâts et impose le statut Venin.", "Up to 5 tiles: {dmg} damage and inflicts Venom."), 5, (1, 5), [hit(11), status("venom")], "Spit", 11),
    "amber_flow": (("Coulée d’ambre", "Amber Flow"), ("Jusqu’à 4 cases : {dmg} dégâts à la cible et à ses voisins. L’ambre poisse tout autour, et le feu n’y prend pas.", "Up to 4 tiles: {dmg} damage to the target and its neighbours. Amber sticks all around, and fire won’t catch on it."), 6, (1, 4), [burst(7), ground(AMBER, 1)], "Shriek", 11),
    "storm_butt": (("Cornes de verre", "Glass Horns"), ("{dmg} dégâts au contact. Repousse de {push} case.", "{dmg} damage in melee. Pushes back {push} tile."), 5, (1, 1), [hit(16), push(1)], "Gore", 1),
    "storm_charge": (("Tonnerre qui marche", "Walking Thunder"), ("Fonce à 2 à 6 cases : {dmg} dégâts, et repousse de {push} cases.", "Charges from 2 to 6 tiles away: {dmg} damage, and pushes back {push} tiles."), 7, (2, 6), [hit(13), push(3)], "Charge", 10),
    "storm_arc": (("Arc bleu", "Blue Arc"), ("Jusqu’à 5 cases : {dmg} dégâts. Près de l’eau ou sous la pluie, le courant court : {current} dégâts de plus.", "Up to 5 tiles: {dmg} damage. Near water or in the rain, the current runs: {current} more damage."), 5, (1, 5), [hit(11), current(7)], "Attack", 10),
    # Ce qu'on apprend d'une grande bête : nul autre ne l'enseigne.
    "skill_take_root": (("Prendre racine", "Take Root"), ("La leçon de Vieille-Racine : le monde peut bien venir à toi. Absorbe {block} dégâts, et des ronces poussent tout autour de toi.", "Old Root’s lesson: let the world come to you. Absorbs {block} damage, and brambles grow all around you."), 5, SELF, [block(9), ground(BRAMBLE, 1)], "Melee_Block", 0, "root_snare"),
    "skill_dart_volley": (("Volée de dards", "Dart Volley"), ("L’argument préféré de la Reine. Jusqu’à 4 cases : {dmg} dégâts à la cible et à ses voisins, et impose Venin à la cible.", "The Queen’s favourite argument. Up to 4 tiles: {dmg} damage to the target and its neighbours, and inflicts Venom on the target."), 5, (1, 4), [burst(5), status("venom")], "Throw", 11, "amber_lance"),
    "skill_thunder_step": (("Coup de tonnerre", "Thunderclap"), ("D’abord l’éclair, ensuite le bruit, ensuite plus personne. {dmg} dégâts au contact, repousse de {push} cases. Près de l’eau ou sous la pluie : {current} dégâts de plus.", "First the flash, then the noise, then nobody. {dmg} damage in melee, pushes back {push} tiles. Near water or in the rain: {current} more damage."), 5, (1, 1), [current(6), hit(8), push(2)], "Melee_1H_Attack_Slice_Horizontal", 10, "storm_charge"),
}


def pack(boss=False, **k):
    return k


HOG = dict(IdleAnimation="Idle", DeathVariants='raw:PackedStringArray("Death_B")', HitRightAnimation="Idle_HitReact_Right", HitLeftAnimation="Idle_HitReact_Left", IdleVariants='raw:PackedStringArray("Idle_2", "Eating")', SprintAnimation="Gallop",
           WalkAnimation="Walk", RunAnimation="Trot", HitAnimation="Idle_HitReact_Left", DeathAnimation="Death", Body=0)
BUG = dict(IdleAnimation="Idle", WalkAnimation="Walk", HitAnimation="Hit", DeathAnimation="Death", Body=0)


def look(base, scale, height, voice, pitch, color, stride=None):
    """Les allures suivent la taille : une bête plus grande fait de plus grands pas."""
    fields = dict(base, Scale=scale, LabelHeight=height, Voice=voice, SoundPitch=pitch, ImpactColor=f"raw:Color({color}, 1)")
    if base is HOG:
        k = scale / (stride or .44)
        fields.update(SprintPace=round(6.3 * k, 2), WalkPace=round(1.6 * k, 2), RunPace=round(2.94 * k, 2))
    else:
        fields.update(WalkPace=1.5)
    return fields


# espèce : modèle, village, nom, pluriel, texte du bestiaire, chiffres, cartes, apparence, butin (objet, chance, min, max), trophée
MONSTERS = {
    "stump_boar": dict(glb="sanglier_souche", region="essarts", name=("Sanglier-souche", "Stump Boar"), plural=("Sangliers-souches", "Stump Boars"),
        lore=("Il s’est endormi sous un arbre, un automne. L’arbre a continué. Depuis, on le prend pour une souche, jusqu’au moment où la souche vous prend.", "It fell asleep under a tree one autumn. The tree carried on. People take it for a stump ever since, right up until the stump takes them."),
        stats=dict(Level=5, MaxHp=36, DecisionPoints=11, IsHeavy=True, Armor=1, SeeksContact=True, Temperament=2, SightRange=9.0, SightHalfAngle=60.0, HearingRange=5.0, SmellRange=5.0, ChaseSpeed=6.0, Memory=4.0, AvoidLevelGap=99, WanderRadius=1, TerritoryRadius=1, CarcassKilos=140.0),
        deck=["stump_gore", "stump_charge"], look=look(HOG, .58, 2.0, "boar", .82, "0.75, 0.55, 0.35"), loot=[("heartwood", .5, 1, 1), ("wood_log", .9, 1, 3), ("leather", .5, 1, 2)], trophy="trophy_sanglier"),
    "bramble_crawler": dict(glb="rampe_ronce", region="essarts", name=("Rampe-ronce", "Bramblecreeper"), plural=("Rampe-ronces", "Bramblecreepers"),
        lore=("Une haie qui en a eu assez de rester dehors. Elle fleurit deux fois par an, et mord le reste du temps.", "A hedge that got tired of staying put. It flowers twice a year, and bites the rest of the time."),
        stats=dict(Level=4, MaxHp=25, DecisionPoints=10, WalksWebs=True, KeepsDistance=False, StatusPreference=4, Instinct=True, Temperament=0, SightRange=11.0, SightHalfAngle=80.0, HearingRange=8.0, SmellRange=4.0, ChaseSpeed=5.0, Memory=5.0, AvoidLevelGap=99, WanderRadius=1, CarcassKilos=30.0),
        deck=["bramble_lash", "bramble_bind", "bramble_lash"], look=look(BUG, .62, 1.35, "spider", .8, "0.45, 0.75, 0.35"), loot=[("plant_fiber", .9, 1, 3), ("bitter_root", .5, 1, 1), ("vanilla_pod", .15, 1, 1)], trophy="trophy_legs"),
    "orchard_hornet": dict(glb="frelon_verger", region="valronce", name=("Frelon des vergers", "Orchard Hornet"), plural=("Frelons des vergers", "Orchard Hornets"),
        lore=("Trop de fruits trop mûrs, trop longtemps. Il ne vole plus, il court. Les gens disaient que c’était mieux avant ; pour une fois, ils ont raison.", "Too much overripe fruit, for too long. It no longer flies, it runs. People say things were better before; for once they’re right."),
        stats=dict(Level=6, MaxHp=21, DecisionPoints=10, WalksWebs=True, PackTactics=True, KeepsDistance=True, StatusPreference=4, Temperament=0, SightRange=13.0, SightHalfAngle=120.0, HearingRange=9.0, SmellRange=4.0, ChaseSpeed=6.6, Memory=6.0, AvoidLevelGap=99, WanderRadius=2, CompanionCount=2, CarcassKilos=25.0),
        deck=["hornet_sting", "hornet_dart"], look=look(BUG, .62, 1.3, "spider", 1.35, "1, 0.75, 0.25"), loot=[("venom_gland", .3, 1, 1), ("honey_jar", .2, 1, 1), ("letchi", .5, 1, 3)], trophy="trophy_legs"),
    "honey_bear": dict(glb="ours_miel", region="valronce", name=("Ours-ruche", "Hive Bear"), plural=("Ours-ruches", "Hive Bears"),
        lore=("Les abeilles ont d’abord construit dessus pendant qu’il dormait. Il s’est réveillé, il a goûté. Ils ont trouvé un arrangement.", "The bees started building on it while it slept. It woke up and had a taste. They came to an arrangement."),
        stats=dict(Level=9, MaxHp=58, DecisionPoints=11, IsHeavy=True, SeeksContact=True, Instinct=True, CritChance=5, Temperament=2, SightRange=10.0, SightHalfAngle=65.0, HearingRange=6.0, SmellRange=8.0, ChaseSpeed=5.6, Memory=6.0, AvoidLevelGap=99, WanderRadius=1, TerritoryRadius=2, CarcassKilos=210.0),
        deck=["honey_claw", "honey_slap", "honey_feast"], look=look(HOG, .82, 2.5, "bear", .95, "1, 0.7, 0.3", .75), loot=[("honey_jar", 1.0, 1, 2), ("leather", .7, 1, 2), ("mana_shard", .4, 1, 2)], trophy="trophy_ours_brume"),
    "crag_ram": dict(glb="belier_cornebloc", region="hauteclame", name=("Bélier cornebloc", "Cragram"), plural=("Béliers cornebloc", "Cragrams"),
        lore=("Sa laine est en ardoise. On a essayé de le tondre, une fois. On a gardé les ciseaux, pour montrer aux enfants.", "Its fleece is slate. Someone tried to shear one, once. The shears were kept, to show the children."),
        stats=dict(Level=8, MaxHp=46, DecisionPoints=11, IsHeavy=True, Armor=2, SeeksContact=True, Temperament=2, SightRange=12.0, SightHalfAngle=100.0, HearingRange=6.0, SmellRange=4.0, ChaseSpeed=6.8, Memory=5.0, AvoidLevelGap=99, WanderRadius=2, TerritoryRadius=1, CarcassKilos=130.0),
        deck=["ram_butt", "ram_charge"], look=look(HOG, .60, 1.75, "stag", .8, "0.8, 0.8, 0.85"), loot=[("flat_stone", .9, 1, 3), ("iron_ore", .6, 1, 2), ("moonstone", .25, 1, 1), ("leather", .4, 1, 1)], trophy="trophy_cerf_brume"),
    "storm_beetle": dict(glb="scarabee_orage", region="hauteclame", name=("Scarabée d’orage", "Storm Beetle"), plural=("Scarabées d’orage", "Storm Beetles"),
        lore=("Il attend l’éclair au sommet des rochers, corne en l’air. Quand il l’a eu, il cherche à qui le donner.", "It waits for the lightning on top of the rocks, horn in the air. Once it’s got it, it looks for someone to give it to."),
        stats=dict(Level=10, MaxHp=52, DecisionPoints=11, WalksWebs=True, Armor=2, KeepsDistance=True, Temperament=0, SightRange=13.0, SightHalfAngle=110.0, HearingRange=8.0, SmellRange=3.0, ChaseSpeed=5.2, Memory=6.0, AvoidLevelGap=99, WanderRadius=1, CarcassKilos=70.0),
        deck=["beetle_spark", "beetle_horn", "beetle_spark"], look=look(BUG, .80, 1.95, "spider", .65, "0.5, 0.8, 1"), loot=[("mana_shard", .8, 1, 3), ("moonstone", .4, 1, 1), ("mana_crystal", .08, 1, 1)], trophy="trophy_legs"),
    "old_root": dict(glb="vieille_racine", region="essarts", great=True, name=("Vieille-Racine", "Old Root"), plural=("Vieilles-Racines", "Old Roots"),
        lore=("Un chêne lui a poussé sur le dos, et un nid de mésanges dans le chêne. Elle fait très attention aux mésanges.", "An oak has grown on its back, and a nest of tits in the oak. It is very careful of the tits."),
        stats=dict(Level=8, MaxHp=92, DecisionPoints=11, IsHeavy=True, WalksWebs=True, Armor=1, IsBoss=True, SeeksContact=True, Temperament=0, SightRange=12.0, SightHalfAngle=80.0, HearingRange=7.0, SmellRange=8.0, ChaseSpeed=5.4, Memory=6.0, AvoidLevelGap=99, WanderRadius=0, TerritoryRadius=2, CarcassKilos=600.0),
        deck=["root_gore", "root_charge", "root_snare"], look=look(HOG, .95, 4.4, "boar", .55, "0.55, 0.7, 0.3"), loot=[("heartwood", 1.0, 4, 6), ("mana_crystal", 1.0, 1, 1)], trophy="trophy_sanglier"),
    "amber_queen": dict(glb="reine_ambree", region="valronce", great=True, name=("La Reine ambrée", "The Amber Queen"), plural=("Reines ambrées", "Amber Queens"),
        lore=("Elle ne pond plus depuis longtemps. Elle garde. Quoi, personne n’est revenu avec la réponse, mais plusieurs en sont revenus collants.", "She hasn’t laid in a long time. She guards. What, no one has come back with the answer, though several have come back sticky."),
        stats=dict(Level=12, MaxHp=128, DecisionPoints=12, IsHeavy=True, WalksWebs=True, Armor=2, IsBoss=True, StatusPreference=3, Temperament=0, SightRange=13.0, SightHalfAngle=120.0, HearingRange=9.0, SmellRange=6.0, ChaseSpeed=5.2, Memory=7.0, AvoidLevelGap=99, WanderRadius=0, TerritoryRadius=2, CarcassKilos=260.0),
        deck=["amber_mandible", "amber_lance", "amber_flow"], look=look(BUG, 1.15, 2.6, "spider", .9, "1, 0.65, 0.15"), loot=[("honey_jar", 1.0, 3, 5), ("venom_gland", 1.0, 2, 3), ("mana_crystal", 1.0, 1, 2)], trophy="trophy_legs"),
    "thunderhorn": dict(glb="cornefoudre", region="hauteclame", great=True, name=("Cornefoudre", "Thunderhorn"), plural=("Cornefoudres", "Thunderhorns"),
        lore=("L’éclair est tombé dessus quand il était petit. Il l’a gardé. Les jours de beau temps, il s’ennuie, et on entend rouler les pierres.", "Lightning struck it when it was small. It kept it. On fine days it gets bored, and you can hear the stones rolling."),
        stats=dict(Level=14, MaxHp=150, DecisionPoints=12, IsHeavy=True, Armor=3, IsBoss=True, SeeksContact=True, Temperament=0, SightRange=14.0, SightHalfAngle=100.0, HearingRange=8.0, SmellRange=5.0, ChaseSpeed=6.0, Memory=7.0, AvoidLevelGap=99, WanderRadius=0, TerritoryRadius=2, CarcassKilos=420.0),
        deck=["storm_butt", "storm_charge", "storm_arc"], look=look(HOG, .98, 3.3, "stag", .55, "0.55, 0.85, 1"), loot=[("moonstone", 1.0, 3, 5), ("mana_crystal", 1.0, 2, 3)], trophy="trophy_cerf_brume"),
}

# Trait du noyau : qui le porte.
TRAITS = {"thick_blood": ["stump_boar", "honey_bear", "old_root"], "sticky": ["bramble_crawler"], "venomous": ["orchard_hornet", "amber_queen"], "stone_skin": ["crag_ram"], "second_bite": ["storm_beetle", "thunderhorn"]}

ITEMS = {
    "bark_crown": (("Couronne d’écorce", "Bark Crown"), ("Les feuilles poussent encore. Ne la pose pas trop près d’une fenêtre, elle se tourne vers le soleil.", "The leaves are still growing. Don’t leave it near a window; it turns to face the sun."), dict(Weight=.8, Price=1800, Gear=1, Knack=9, KnackAmount=3, MaxHp=4, Solidity=260, FullRepairPrice=320)),
    "amber_drop": (("Goutte de la Reine", "The Queen’s Drop"), ("Il y a quelqu’un de très petit dedans, et de très vexé.", "There’s someone very small in there, and very offended."), dict(Weight=.3, Price=3200, Gear=2, Knack=10, KnackAmount=30)),
    "storm_earring": (("Éclat de Cornefoudre", "Thunderhorn Shard"), ("Elle grésille quand on ment près d’elle. Ou quand il va pleuvoir. Ce n’est pas toujours pratique.", "It crackles when someone lies nearby. Or when it’s about to rain. This isn’t always helpful."), dict(Weight=.2, Price=4200, Gear=3, Knack=11, KnackAmount=5)),
}

BLAST, LINE, RING = 0, 1, 2
GREATS = {
    "old_root": dict(trace="trace_root", rare="bark_crown", card="skill_take_root",
        blow=dict(BlowName=("La chute du chêne", "The Oak Falls"), BlowDamage=16, BlowGround=BRAMBLE, BlowShape=LINE, BlowReach=0, AngryShape=RING, AngryReach=2, Rage=2, AngryCry=("La forêt gronde.", "The forest growls.")),
        prompt=("regarder l’arbre arraché", "look at the uprooted tree"), title=("Un arbre arraché", "An Uprooted Tree"),
        signs=[("Le tronc a cédé d’un coup, à hauteur d’épaule. À hauteur d’épaule de quoi, c’est une autre question. Dans les empreintes, des pousses vertes, déjà hautes comme la main. Les sillons s’en vont {lieu}.", "The trunk gave way in one go, at shoulder height. Whose shoulder is another matter. In the prints there are green shoots, already a hand high. The furrows lead away {lieu}."),
               ("Encore un arbre, plus gros. Celui-là, on s’est gratté dessus : l’écorce est lisse, polie, et il y a une plume de mésange collée dans la sève. C’est tout frais. Ça continue {lieu}.", "Another tree, a bigger one. This one was for scratching on: the bark is smooth and polished, with a tit’s feather stuck in the sap. Quite fresh. It carries on {lieu}.")],
        hearsay=("« {lieu}, il y a des arbres arrachés dont personne ne se vante. Un bûcheron laisse des copeaux. Là, il n’y a que des empreintes, et il pousse des fleurs dedans. »", "“{lieu}, there are uprooted trees nobody’s bragging about. A woodcutter leaves chips. There, it’s only hoofprints, and flowers growing in them.”"),
        story=("L’arbre est resté debout. Dans le nid, ça piaille : ils n’ont rien remarqué. Tu remets un peu de terre sur les racines avant de partir.", "The tree is still standing. In the nest they’re cheeping: they never noticed a thing. You put a little earth back over the roots before you go.")),
    "amber_queen": dict(trace="trace_amber", rare="amber_drop", card="skill_dart_volley", kin="orchard_hornet", count=2,
        blow=dict(BlowName=("Pluie d’ambre", "Amber Rain"), BlowDamage=22, BlowGround=AMBER, BlowShape=BLAST, BlowReach=1, AngryShape=BLAST, AngryReach=2, Rage=2, AngryCry=("Elle appelle.", "She calls.")),
        prompt=("toucher l’ambre", "touch the amber"), title=("Une flaque d’ambre", "A Pool of Amber"),
        signs=[("C’est tiède, et ça sent la pomme trop mûre. Il y a une aile prise dedans, aussi longue que ton bras. Les gouttes font une ligne {lieu}, comme si quelqu’un était parti avec un pot percé.", "It’s warm, and it smells of overripe apples. There’s a wing caught in it, as long as your arm. The drops make a line {lieu}, as if someone had walked off with a leaky pot."),
               ("Un pan de rayon entier, tombé là. Chaque alvéole est fermée à la cire, sauf une, où l’on a rangé une petite cuillère. Tu ne sais pas pourquoi, mais tu regardes derrière toi. Ça continue {lieu}.", "A whole slab of comb, dropped here. Every cell is sealed with wax except one, where someone has put away a teaspoon. You don’t know why, but you look behind you. It carries on {lieu}.")],
        hearsay=("« {lieu}, l’ambre coule en plein été, et pas des arbres. J’en ai ramassé un morceau. Il m’a semblé qu’on me regardait partir. Je l’ai reposé. »", "“{lieu}, there’s amber running in high summer, and not from the trees. I picked up a piece. I felt something watching me leave. I put it back.”"),
        story=("Derrière elle, dans l’ambre, des dizaines de petites choses perdues : des cuillères, un dé, une chaussure d’enfant. Tout est rangé par taille. Elle gardait ça.", "Behind her, in the amber, dozens of small lost things: spoons, a thimble, a child’s shoe. All arranged by size. That was what she was guarding.")),
    "thunderhorn": dict(trace="trace_storm", rare="storm_earring", card="skill_thunder_step", rain=True,
        blow=dict(BlowName=("Le ciel tombe", "The Sky Falls"), BlowDamage=26, BlowGround=RUBBLE, BlowShape=LINE, BlowReach=0, AngryShape=BLAST, AngryReach=2, Rage=3, AngryCry=("Il fait venir la pluie.", "It brings the rain.")),
        prompt=("regarder le rocher fendu", "look at the split rock"), title=("Un rocher fendu", "A Split Rock"),
        signs=[("La pierre est ouverte en deux, bien au milieu, et il y a encore du bleu au fond. Tes cheveux se dressent un peu. L’herbe est brûlée en étoile, et une branche de l’étoile est plus longue que les autres : {lieu}.", "The stone is split in two, right down the middle, and there’s still some blue at the bottom. Your hair stands up a little. The grass is burnt in a star, and one arm of the star is longer than the others: {lieu}."),
               ("Un autre. Celui-ci fume. Il n’a pas plu depuis des jours, et pourtant, au loin, ça gronde, très bas, comme un ventre vide. Ça vient de là-bas, {lieu}.", "Another one. This one’s smoking. It hasn’t rained in days, and yet far off something rumbles, very low, like an empty stomach. It’s coming from over there, {lieu}.")],
        hearsay=("« {lieu}, le tonnerre gronde par beau temps. Romaric a compté : l’éclair vient après. Ce n’est pas dans cet ordre-là, d’habitude. »", "“{lieu}, there’s thunder in fine weather. Romaric counted: the lightning comes after. That’s not the usual order.”"),
        story=("La pluie s’arrête d’un coup, comme si on avait fermé une porte. Un bout de corne grésille encore dans l’herbe. Au loin, les pierres se taisent, et c’est presque triste.", "The rain stops all at once, as if someone had closed a door. A piece of horn is still crackling in the grass. Far off the stones have gone quiet, and it’s almost sad.")),
}


def cards():
    for id_, (name, text, cost, (near, far), effects, clip, strike, *image) in CARDS.items():
        self_ = far == 0
        write(f"Data/Cards/{id_}.tres", "CardResource", D + "CardResource.cs", dict(
            Id=id_, Name=say(name), Description=say(text), Kind=1 if self_ else 0, Targeting=1 if self_ else 0, Cost=cost, MinRange=near, MaxRange=far, RequiresLineOfSight=not self_,
            Effects=effects, AnimationName=clip, Strike=strike, Illustration=f"res:Texture2D|Assets/CardArt/{image[0] if image else id_}.png"))


def monsters():
    for id_, m in MONSTERS.items():
        write(f"Data/Monsters/Regions/{id_}.tres", "MonsterResource", D + "MonsterResource.cs", dict(
            Id=id_, Name=say(m["name"]), PluralName=say(m["plural"]), Lore=say(m["lore"]), Region=m["region"], Portrait=f"res:Texture2D|Assets/Textures/Portraits/{id_}.png", Trophy=f"res:PackedScene|Assets/Models/Generated/tavern/{m['trophy']}.glb",
            **m["stats"], Deck=[f"res:Resource|Data/Cards/{c}.tres" for c in m["deck"]],
            Visual=(D + "UnitVisualResource.cs", dict(Model=f"res:PackedScene|Assets/Models/Generated/creatures/{m['glb']}.glb", **m["look"])),
            Loot=[(D + "LootEntryResource.cs", dict(Item=f"res:Resource|Data/Items/{i}.tres", Chance=c, Min=a, Max=b)) for i, c, a, b in m["loot"]]))


def items():
    for id_, (name, text, stats) in ITEMS.items():
        write(f"Data/Items/{id_}.tres", "ItemResource", D + "ItemResource.cs", dict(Id=id_, Name=say(name), Description=say(text), Icon=f"res:Texture2D|Assets/Textures/Items/{id_}.png", **stats))


def greats():
    for id_, g in GREATS.items():
        blow = {k: say(v) if isinstance(v, tuple) else v for k, v in g["blow"].items()}
        kin = dict(Kin=f"res:Resource|Data/Monsters/Regions/{g['kin']}.tres", KinCount=g["count"]) if "kin" in g else {}
        write(f"Data/Greats/{id_}.tres", "GreatBeastResource", D + "GreatBeastResource.cs", dict(
            Beast=f"res:Resource|Data/Monsters/Regions/{id_}.tres", Trace=f"res:PackedScene|Assets/Models/Generated/traces/{g['trace']}.glb", Prompt=say(g["prompt"]), Title=say(g["title"]),
            Signs="raw:PackedStringArray(" + ", ".join(quote(say(s)) for s in g["signs"]) + ")", Hearsay=say(g["hearsay"]), Story=say(g["story"]), **blow, CallsRain=g.get("rain", False), **kin,
            MasterCard=f"res:Resource|Data/Cards/{g['card']}.tres", RarePiece=f"res:Resource|Data/Items/{g['rare']}.tres"))


def register():
    """Inscrit tout au catalogue, une seule fois."""
    path = os.path.join(ROOT, "Data", "catalog.tres")
    text = open(path, encoding="utf-8").read()
    for list_, prefix, folder, ids in (("Items", "rg", "Data/Items", ITEMS), ("Monsters", "rm", "Data/Monsters/Regions", MONSTERS), ("Greats", "gb", "Data/Greats", GREATS)):
        for id_ in ids:
            key = f"{prefix}_{id_}"
            if f'id="{key}"' in text:
                continue
            spot = text.rindex("[ext_resource")
            end = text.index("\n", spot) + 1
            text = text[:end] + f'[ext_resource type="Resource" path="res://{folder}/{id_}.tres" id="{key}"]\n' + text[end:]
            if not re.search(rf"^{list_} = \[", text, flags=re.M):
                text = text.rstrip("\n") + f"\n{list_} = []\n"
            text = re.sub(rf"^({list_} = \[)([^\n]*)\]$", lambda m: f'{m[1]}{m[2]}{", " if m[2] else ""}ExtResource("{key}")]', text, count=1, flags=re.M)
    open(path, "w", encoding="utf-8", newline="\n").write(text)
    for trait, ids in TRAITS.items():
        path = os.path.join(ROOT, "Data", "CardTraits", trait + ".tres")
        text = open(path, encoding="utf-8").read()
        for id_ in ids:
            if f'"{id_}"' not in text:
                text = re.sub(r'(Species = Array\[String\]\(\[[^\]]*)\]', rf'\1, "{id_}"]', text)
        open(path, "w", encoding="utf-8", newline="\n").write(text)


START, STOP = "# ── bêtes de région (Tools/generer_betes_region.py) ──", "# ── fin des bêtes de région ──"


def english():
    path = os.path.join(ROOT, "Locale", "en.po")
    text = open(path, encoding="utf-8").read()
    if START in text:
        text = text[:text.index(START)] + text[text.index(STOP) + len(STOP):].lstrip("\n")
    known = set(re.findall(r'^msgid (".*")$', text, flags=re.M))
    out = [START]
    for a, b in ENGLISH.items():
        if a != b and quote(a) not in known:
            out.append(f"\n#: bêtes de région\nmsgid {quote(a)}\nmsgstr {quote(b)}")
    open(path, "w", encoding="utf-8", newline="\n").write(text.rstrip("\n") + "\n\n" + "\n".join(out) + "\n" + STOP + "\n")


if __name__ == "__main__":
    cards(), monsters(), items(), greats(), register(), english()
    print(f"{len(CARDS)} cartes, {len(MONSTERS)} espèces, {len(ITEMS)} pièces, {len(GREATS)} grandes bêtes.")
