"""Équipement par niveau : ensembles, armes, recettes, butin et anglais. Usage : python Tools/generer_equipement.py

Écrit Data/Sets, et les pièces nouvelles de Data/Items, Data/Weapons, Data/Held et Data/Recipes ; les inscrit au catalogue.
Les modèles viennent de tenues.py (vêtements) et generer_armes.py (armes), les images de studio_miniatures.py.
À relancer après toute modification d'ici ; ne pas éditer ces .tres à la main.
"""
import os
import re

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
KNACKS = "None Stride Ease Spare Grudge Thorns Patience Pact Chase Rooted Shell Spark Press".split()
HAT, CHEST, GLOVES, PANTS, BOOTS = 1, 4, 5, 7, 8
SMITH, SCULPTOR, TANNER = 3, 4, 7

# Ensemble : niveau, prix de revente d'un plastron, solidité, métier, niveau du métier, bonus à 3 et à 5, matières par « unité », pièces.
# Pièce : nom, anglais, phrase, anglais, puis PV, armure, dégâts, vitesse, poids. Une pièce déjà dans Data/Items n'a que son identifiant.
SETS = {
    "leather": dict(name=("Ensemble de cuir", "Leather Set"), level=1, three=dict(MaxHp=4), five=dict(Knack="Chase", KnackAmount=1), pieces=["leather_cap", "leather_vest", "leather_gloves", "leather_pants", "leather_boots"]),
    "iron": dict(name=("Ensemble de fer", "Iron Set"), level=7, price=140, solidity=200, trade=SMITH, craft=4, three=dict(Armor=1), five=dict(Knack="Thorns", KnackAmount=3), mats=[("iron_ingot", 1), ("leather", .5)], pieces=[
        ("iron_helm", HAT, "Heaume de fer", "Iron Helm", "On y entend surtout sa propre respiration. C’est bon signe.", "Mostly you hear your own breathing. That’s a good sign.", 6, 0, 0, 0, 2.2),
        "banded_vest",
        ("iron_gauntlets", GLOVES, "Gantelets de fer", "Iron Gauntlets", "Idéal pour frapper. Déconseillé pour se gratter.", "Ideal for hitting. Not advised for scratching.", 3, 0, 1, 0, 1.4),
        ("iron_greaves", PANTS, "Cuissots de fer", "Iron Greaves", "S’asseoir demande un plan. S’accroupir, un ami.", "Sitting takes a plan. Crouching takes a friend.", 5, 1, 0, 0, 4.0),
        ("iron_boots", BOOTS, "Solerets de fer", "Iron Sabatons", "Personne ne te marchera plus sur les pieds.", "Nobody will ever step on your toes again.", 4, 0, 0, 5, 2.6)]),
    "shadow": dict(name=("Ensemble d’ombre", "Shadow Set"), level=10, price=150, solidity=180, trade=TANNER, craft=5, three=dict(Speed=8), five=dict(Knack="Stride", KnackAmount=3), mats=[("shadow_fur", 1), ("spider_silk", .5)], pieces=[
        ("shadow_hood", HAT, "Capuche d’ombre", "Shadow Hood", "On ne voit plus ton visage. Ta mère te reconnaîtra quand même.", "Nobody can see your face. Your mother will know you anyway.", 5, 0, 0, 0, .5),
        "shadow_cloak",
        ("shadow_gloves", GLOVES, "Gants d’ombre", "Shadow Gloves", "Ils ne laissent aucune trace, sauf dans le beurre.", "They leave no trace, except in butter.", 3, 0, 2, 0, .4),
        ("shadow_pants", PANTS, "Chausses d’ombre", "Shadow Leggings", "Coupées pour courir, dans un sens comme dans l’autre.", "Cut for running, in either direction.", 5, 0, 0, 4, .9),
        ("shadow_boots", BOOTS, "Bottes d’ombre", "Shadow Boots", "Même les planches qui grincent se retiennent.", "Even creaky floorboards hold it in.", 3, 0, 0, 10, .8)]),
    "chitin": dict(name=("Ensemble de chitine", "Chitin Set"), level=14, price=260, solidity=260, trade=TANNER, craft=5, three=dict(MaxHp=10), five=dict(Knack="Rooted", KnackAmount=4), mats=[("chitin_plate", 1), ("spider_silk", .5)], pieces=[
        ("chitin_helm", HAT, "Casque de chitine", "Chitin Helm", "Les antennes ne captent rien. On a vérifié.", "The feelers don’t pick anything up. We checked.", 9, 0, 0, 0, 1.2),
        ("chitin_plate_vest", CHEST, "Carapace de chitine", "Chitin Carapace", "L’ancien propriétaire n’en a plus l’usage. L’inverse serait inquiétant.", "The previous owner no longer needs it. The opposite would be worrying.", 15, 2, 0, 0, 5.0),
        ("chitin_gloves", GLOVES, "Pinces de chitine", "Chitin Claws", "Elles ouvrent les noix, les pots et les conversations.", "They open nuts, jars and conversations.", 5, 0, 2, 0, .9),
        ("chitin_greaves", PANTS, "Jambières de chitine", "Chitin Greaves", "Elles font un petit bruit de criquet. On s’y attache.", "They chirp a little, like a cricket. You grow fond of it.", 9, 1, 0, 0, 2.2),
        ("chitin_boots", BOOTS, "Griffes de chitine", "Chitin Treads", "Elles tiennent sur tout, y compris sur les tapis des autres.", "They grip anything, including other people’s rugs.", 6, 0, 0, 8, 1.4)]),
    "frost": dict(name=("Ensemble de givre", "Frost Set"), level=18, price=420, solidity=300, trade=SMITH, craft=5, three=dict(MaxHp=12, Armor=1), five=dict(Knack="Patience", KnackAmount=7), mats=[("frost_crystal", 1), ("iron_ingot", .5), ("bear_claw", .25)], pieces=[
        ("frost_helm", HAT, "Couronne de givre", "Frost Crown", "La tête froide, au sens propre.", "Keeping a cool head, quite literally.", 13, 0, 0, 0, 1.6),
        ("frost_plate", CHEST, "Cuirasse de givre", "Frost Cuirass", "Elle garde le déjeuner au frais, à condition de le porter dessous.", "Keeps your lunch chilled, if you wear it underneath.", 20, 2, 0, 0, 7.0),
        ("frost_gauntlets", GLOVES, "Gantelets de givre", "Frost Gauntlets", "Une poignée de main, et l’affaire est conclue. Très vite.", "One handshake and the deal is done. Very quickly.", 7, 0, 3, 0, 1.6),
        ("frost_greaves", PANTS, "Jambières de givre", "Frost Greaves", "En été, tu auras beaucoup d’amis.", "In summer you will have many friends.", 13, 1, 0, 0, 3.6),
        ("frost_boots", BOOTS, "Bottes de givre", "Frost Boots", "Elles ne glissent pas. C’est le sol qui glisse.", "They don’t slip. It’s the ground that slips.", 9, 0, 0, 8, 2.0)]),
    "cursed": dict(name=("Ensemble maudit", "Cursed Set"), level=24, price=800, solidity=340, trade=SMITH, craft=6, three=dict(Power=1, MaxHp=10), five=dict(Knack="Grudge", KnackAmount=3), mats=[("cursed_plate", 1), ("orc_tusk", .5), ("mana_crystal", .5)], pieces=[
        ("cursed_helm", HAT, "Heaume maudit", "Cursed Helm", "Il chuchote. Des recettes de soupe, surtout.", "It whispers. Soup recipes, mostly.", 14, 0, 0, 0, 3.0),
        ("cursed_plate_vest", CHEST, "Armure maudite", "Cursed Armor", "Elle a déjà porté trois chevaliers. Elle préfère le quatrième.", "It has worn three knights already. It prefers the fourth.", 19, 3, 0, 0, 11.0),
        ("cursed_gauntlets", GLOVES, "Gantelets maudits", "Cursed Gauntlets", "Ils serrent le poing sans demander.", "They clench without asking.", 7, 0, 3, 0, 2.2),
        ("cursed_greaves", PANTS, "Jambières maudites", "Cursed Greaves", "Elles connaissent le chemin. Pas le tien.", "They know the way. Not your way.", 13, 1, 0, 0, 5.2),
        ("cursed_boots", BOOTS, "Solerets maudits", "Cursed Sabatons", "On entend toujours un pas de trop.", "There is always one footstep too many.", 9, 0, 0, 8, 3.2)]),
    "dragon": dict(name=("Ensemble du dragon", "Dragon Set"), level=32, price=2200, solidity=420, trade=SMITH, craft=6, three=dict(MaxHp=20, Power=1), five=dict(Knack="Spark", KnackAmount=8), mats=[("dragon_scale", .5), ("naga_scale", 1), ("ogre_bone", .5)], pieces=[
        ("dragon_helm", HAT, "Heaume du dragon", "Dragon Helm", "Les cornes passent mal les portes. Les portes s’y feront.", "The horns don’t fit through doors. The doors will adapt.", 18, 1, 0, 0, 2.8),
        ("dragon_plate", CHEST, "Cuirasse du dragon", "Dragon Cuirass", "Tiède en toute saison. Ne pas demander pourquoi.", "Warm all year round. Don’t ask why.", 26, 3, 0, 0, 9.0),
        ("dragon_gauntlets", GLOVES, "Serres du dragon", "Dragon Talons", "Pour prendre les choses en main. Toutes les choses.", "For taking matters into your own hands. All matters.", 10, 0, 4, 0, 1.9),
        ("dragon_greaves", PANTS, "Jambières du dragon", "Dragon Greaves", "Chaque écaille a refusé d’être la dernière.", "Every scale refused to be the last one.", 17, 1, 0, 0, 4.2),
        ("dragon_boots", BOOTS, "Bottes du dragon", "Dragon Boots", "L’herbe se couche avant que tu arrives.", "The grass lies down before you arrive.", 12, 0, 0, 12, 2.4)]),
}
# Combien d'« unités » de matière et quel prix, selon la place.
SIZE = {HAT: (4, .5), CHEST: (8, 1), GLOVES: (4, .45), PANTS: (6, .7), BOOTS: (4, .5)}

# Armes : niveau, dégâts, magie, parade, critique en plus, prix d'une remise à neuf, solidité, niveau du métier, matières, puis nom et phrase par famille.
TIERS = {
    "steel": dict(level=7, power=2, spell=3, block=1, crit=2, repair=95, solidity=320, craft=4, mats={"iron_ingot": 4, "leather": 1, "wood_log": 1}, names={
        "axe": ("Hache d’acier", "Steel Axe", "Elle fend le bois, et les discussions.", "Splits wood, and arguments."),
        "lance": ("Lance d’acier", "Steel Spear", "Le bout pointu va vers l’autre.", "The pointy end goes toward the other fellow."),
        "bow": ("Arc renforcé", "Reinforced Bow", "Il grince un peu. C’est de l’impatience.", "It creaks a little. That’s impatience."),
        "dagger": ("Dague d’acier", "Steel Dagger", "Petite, polie, et très directe.", "Small, polite, and very direct."),
        "staff": ("Bâton cerclé", "Banded Staff", "Assez de fer pour convaincre ceux que la magie laisse froids.", "Enough iron to persuade those unmoved by magic."),
        "shield": ("Pavois d’acier", "Steel Shield", "Il a une bosse. Elle n’est pas d’origine.", "It has a dent. The dent is not original.")}),
    "chitin": dict(level=14, power=3, spell=4, block=2, crit=3, repair=190, solidity=360, craft=5, mats={"chitin_plate": 5, "iron_ingot": 2, "spider_silk": 1}, names={
        "sword": ("Lame-mandibule", "Mandible Blade", "Elle mord des deux côtés.", "It bites on both sides."),
        "axe": ("Hache-mandibule", "Mandible Axe", "Deux mâchoires, un seul avis.", "Two jaws, one opinion."),
        "lance": ("Dard de chitine", "Chitin Stinger", "Le mille-pattes en avait un autre. Il ne s’en sert plus non plus.", "The centipede had another one. It’s not using that one either."),
        "bow": ("Arc-élytre", "Wing-case Bow", "Il bourdonne quand la flèche part.", "It buzzes when the arrow leaves."),
        "dagger": ("Crochet", "Pincer", "Courbe, pour ceux qui se croyaient à l’abri derrière un bras.", "Curved, for those who felt safe behind an arm."),
        "staff": ("Bâton de la ruche", "Hive Staff", "Il y a encore quelqu’un dedans. Il est d’accord.", "There’s still someone in there. They’re fine with it."),
        "shield": ("Écu-carapace", "Carapace Shield", "Le dos d’un autre. C’est toujours ça de moins sur le tien.", "Someone else’s back. Less trouble for yours.")}),
    "frost": dict(level=18, power=4, spell=5, block=3, crit=4, repair=320, solidity=400, craft=5, mats={"frost_crystal": 5, "iron_ingot": 3, "moonstone": 1}, names={
        "sword": ("Lame de givre", "Frost Blade", "Ne pas la lécher. On ne le dira qu’une fois.", "Do not lick it. You’ll only be told once."),
        "axe": ("Hache de givre", "Frost Axe", "Elle coupe net. Le reste casse.", "It cuts clean. The rest shatters."),
        "lance": ("Glaçon de guerre", "War Icicle", "Tombé d’un toit très, très haut.", "Fell off a very, very high roof."),
        "bow": ("Arc de givre", "Frost Bow", "La corde chante faux quand il fait doux.", "The string sings flat in mild weather."),
        "dagger": ("Éclat de givre", "Frost Shard", "L’hiver, en format de poche.", "Winter, pocket-sized."),
        "staff": ("Bâton d’hiver", "Winter Staff", "Il neige un peu autour. Les voisins se plaignent.", "It snows a little around it. The neighbors complain."),
        "shield": ("Écu de givre", "Frost Shield", "On voit au travers. L’ennemi aussi, et il regrette.", "You can see through it. So can the enemy, to his regret.")}),
    "cursed": dict(level=24, power=5, spell=6, block=4, crit=5, repair=600, solidity=440, craft=6, mats={"cursed_plate": 5, "orc_tusk": 2, "mana_crystal": 2}, names={
        "sword": ("Épée maudite", "Cursed Sword", "Elle rentre au fourreau à contrecœur.", "It goes back in the scabbard under protest."),
        "axe": ("Hache du bourreau", "Headsman’s Axe", "Très demandée, jamais par les mêmes.", "In great demand, never by the same people."),
        "lance": ("Lance noire", "Black Lance", "Elle montre toujours quelqu’un du doigt.", "It is always pointing at someone."),
        "bow": ("Arc des regrets", "Bow of Regrets", "Ses flèches arrivent avec des excuses.", "Its arrows arrive with apologies."),
        "dagger": ("Rancune", "Spite", "Elle n’oublie rien. Surtout pas les dos.", "It forgets nothing. Least of all backs."),
        "staff": ("Bâton du veilleur mort", "Dead Watchman’s Staff", "La lanterne s’allume seule. Autant ne pas demander.", "The lantern lights itself. Best not to ask."),
        "shield": ("Écu maudit", "Cursed Shield", "Il a l’air fâché. Il l’est, mais pas contre toi.", "It looks angry. It is, but not at you.")}),
    "dragon": dict(level=32, power=7, spell=8, block=6, crit=7, repair=1400, solidity=520, craft=6, mats={"dragon_scale": 2, "naga_scale": 3, "mana_crystal": 4}, names={
        "sword": ("Croc du dragon", "Dragon Fang", "Le dragon en avait soixante. Il en reste cinquante-neuf.", "The dragon had sixty. Fifty-nine remain."),
        "axe": ("Aile du dragon", "Dragon Wing", "Elle ne vole pas. Ce qu’elle touche, si.", "It doesn’t fly. What it hits does."),
        "lance": ("Queue du dragon", "Dragon Tail", "La partie du dragon qu’on oublie de surveiller.", "The part of the dragon people forget to watch."),
        "bow": ("Souffle du dragon", "Dragon Breath", "La corde est tiède. La flèche, beaucoup moins longtemps.", "The string is warm. The arrow is warmer."),
        "dagger": ("Griffe du dragon", "Dragon Claw", "La plus petite des griffes. Ça reste une griffe.", "The smallest of its claws. Still a claw."),
        "staff": ("Cœur du dragon", "Dragon Heart", "Il bat encore, une fois par jour, à midi.", "It still beats, once a day, at noon."),
        "shield": ("Écaille du dragon", "Dragon Scale", "Une seule écaille. Imagine l’animal.", "A single scale. Picture the animal.")}),
}
# Famille : arme qui prête ses cartes et sa façon d'être tenue, modèle, métier, critique de base, puissance retirée (le bâton compte sur la magie).
FAMILIES = {
    "sword": ("steel_sword", "epee", SMITH, 10), "axe": ("battle_axe", "hache", SMITH, 6), "lance": ("guard_spear", "lance", SMITH, 7), "bow": ("ash_bow", "arc", SCULPTOR, 10),
    "dagger": ("hunter_dagger", "dague", SMITH, 14), "staff": ("apprentice_staff", "baton", SCULPTOR, 5), "shield": ("round_shield", "ecu", SMITH, 0),
}
MODEL = {"steel": "acier", "chitin": "chitine", "frost": "givre", "cursed": "maudite", "dragon": "dragon"}

# Butin : la bête du niveau perd parfois une pièce toute faite.
DROPS = {
    "hobgoblin": ("iron_gauntlets", "iron_boots"), "bandit_chief": ("iron_helm", "iron_greaves"), "stone_golem": ("banded_vest",),
    "shadow_hound": ("shadow_boots", "shadow_gloves"), "rift_jackal": ("shadow_hood",), "werewolf": ("shadow_pants", "shadow_cloak"),
    "dune_centipede": ("chitin_helm", "chitin_boots"), "ant_soldier": ("chitin_plate_vest", "chitin_greaves", "chitin_gloves"),
    "frost_elf": ("frost_helm", "frost_gauntlets"), "ice_bear": ("frost_boots",), "yeti": ("frost_plate", "frost_greaves"),
    "high_orc": ("cursed_gauntlets",), "death_knight": ("cursed_helm", "cursed_plate_vest", "cursed_greaves", "cursed_boots"),
    "rift_giant": ("dragon_greaves", "dragon_boots"), "elder_dragon": ("dragon_helm", "dragon_plate", "dragon_gauntlets"),
}
RARE_DROP, BOSS_DROP = .04, .20


def read(path):
    return open(os.path.join(ROOT, path), encoding="utf-8", newline="").read().replace("\r\n", "\n")


def write(path, text):
    os.makedirs(os.path.dirname(os.path.join(ROOT, path)), exist_ok=True)
    open(os.path.join(ROOT, path), "w", encoding="utf-8", newline="\n").write(text)


def tres(kind, script, refs, fields, subs=""):
    lines = [f'[gd_resource type="Resource" script_class="{kind}" format=3]', "", f'[ext_resource type="Script" path="res://Scripts/Data/{script}.cs" id="script"]']
    lines += [f'[ext_resource type="{t}" path="res://{p}" id="{i}"]' for i, t, p in refs]
    body = "\n".join(f"{k} = {v}" for k, v in fields.items() if v not in (0, None))
    return "\n".join(lines) + "\n\n" + subs + '[resource]\nscript = ExtResource("script")\n' + body + "\n"


quote = lambda s: '"' + s + '"'
bag = lambda d: "Dictionary[String, int]({" + ", ".join(f'"{k}": {v}' for k, v in d.items()) + "})"


def set_field(path, key, value):
    """Écrit un champ dans une ressource existante."""
    text = read(path)
    line = f"{key} = {value}"
    text = re.sub(rf"^{key} = .*$", line, text, flags=re.M) if re.search(rf"^{key} = ", text, re.M) else text.rstrip("\n") + "\n" + line + "\n"
    write(path, text)


def recipe(item, trade, level, mats, weapon):
    write(f"Data/Recipes/{item}.tres", tres("RecipeResource", "RecipeResource", [], {
        "Id": quote(item), "Profession": trade, "MinLevel": level, "Ingredients": bag(mats), "ResultId": quote(item), "Xp": 25 + level * 5, "Station": 2, "IsWeapon": "true" if weapon else None, "NeedsMaster": "true"}))


def main():
    english, items, weapons, recipes = {}, [], [], []
    for key, data in SETS.items():
        ids = []
        for piece in data["pieces"]:
            if isinstance(piece, str):
                ids.append(piece)
                if data["level"] > 1:
                    set_field(f"Data/Items/{piece}.tres", "Level", data["level"])
                continue
            item, gear, name, name_en, words, words_en, hp, armor, power, speed, weight = piece
            units, share = SIZE[gear]
            ids.append(item)
            english.update({name: name_en, words: words_en})
            price = round(data["price"] * share)
            write(f"Data/Items/{item}.tres", tres("ItemResource", "ItemResource", [("art", "Texture2D", f"Assets/Textures/Items/{item}.png")], {
                "Id": quote(item), "Name": quote(name), "Description": quote(words), "Icon": 'ExtResource("art")', "Weight": weight, "Price": price, "Gear": gear, "Level": data["level"], "DailyStock": 1,
                "MaxHp": hp, "Armor": armor, "Power": power, "Speed": speed, "Solidity": data["solidity"], "FullRepairPrice": max(20, price // 2)}))
            recipe(item, data["trade"], data["craft"], {m: max(1, round(units * k)) for m, k in data["mats"]}, False)
            items.append(item)
            recipes.append(item)
        english[data["name"][0]] = data["name"][1]
        bonus = ""
        for k, (count, what) in enumerate(((3, data["three"]), (5, data["five"]))):
            fields = {**what, **({"Knack": KNACKS.index(what["Knack"])} if "Knack" in what else {})}
            bonus += f'[sub_resource type="Resource" id="bonus{k}"]\nscript = ExtResource("bonus")\nPieces = {count}\n' + "".join(f"{n} = {v}\n" for n, v in fields.items()) + "\n"
        refs = [("bonus", "Script", "Scripts/Data/GearSetBonusResource.cs")] + [(i, "Resource", f"Data/Items/{i}.tres") for i in ids]
        write(f"Data/Sets/{key}.tres", tres("GearSetResource", "GearSetResource", refs, {
            "Id": quote(key), "Name": quote(data["name"][0]), "Pieces": "[" + ", ".join(f'ExtResource("{i}")' for i in ids) + "]", "Bonuses": '[SubResource("bonus0"), SubResource("bonus1")]'}, bonus))

    for tier, data in TIERS.items():
        for family, (name, name_en, words, words_en) in data["names"].items():
            base, model, trade, crit = FAMILIES[family]
            item = f"{tier}_{family}"
            english.update({name: name_en, words: words_en})
            source = read(f"Data/Weapons/{base}.tres")
            held = re.search(r"Data/Held/(\w+)\.tres", source)[1]
            write(f"Data/Held/{item}.tres", re.sub(r"weapons/(?!fourreau)\w+\.glb", f"weapons/{model}_{MODEL[tier]}.glb", re.sub(r'\[ext_resource [^\n]*fourreau[^\n]*\n|^Sheath.*\n', "", read(f"Data/Held/{held}.tres"), flags=re.M)))  # ces lames-là n'entrent dans aucun fourreau
            text = source.replace(f"Data/Held/{held}.tres", f"Data/Held/{item}.tres")
            text = re.sub(r"Assets/Textures/Items/\w+\.png", f"Assets/Textures/Items/{item}.png", text)
            text = re.sub(r"^(Id|Name|Description|Power|SpellPower|Block|CritChance|BuyPrice|Durability|FullRepairPrice|Level) = .*\n", "", text, flags=re.M).rstrip("\n")
            power = {"shield": 0, "staff": data["power"] // 3, "dagger": data["power"] - 1}.get(family, data["power"])
            fields = {"Id": quote(item), "Name": quote(name), "Description": quote(words), "Level": data["level"], "Power": power, "SpellPower": data["spell"] if family == "staff" else 0,
                      "Block": data["block"] if family == "shield" else 0, "CritChance": 0 if family == "shield" else crit + data["crit"], "Durability": data["solidity"], "FullRepairPrice": data["repair"]}
            write(f"Data/Weapons/{item}.tres", text + "\n" + "\n".join(f"{k} = {v}" for k, v in fields.items() if v != 0) + "\n")
            recipe(item, trade, data["craft"], data["mats"], True)
            weapons.append(item)
            recipes.append(item)
    set_field("Data/Weapons/steel_sword.tres", "Level", 7)
    set_field("Data/Weapons/steel_sword.tres", "Power", 2)

    for beast, pieces in DROPS.items():
        text = read(f"Data/Monsters/{beast}.tres")
        text = re.sub(r'\[ext_resource [^\n]*id="gear_\w+"\]\n', "", text)
        text = re.sub(r'\[sub_resource type="Resource" id="drop_\w+"\]\n.*?\n\n', "", text, flags=re.S)
        text = re.sub(r', SubResource\("drop_\w+"\)', "", text)
        script = re.search(r'LootEntryResource\.cs" id="(\w+)"', text)[1]
        chance = BOSS_DROP if "IsBoss = true" in text else RARE_DROP
        refs = "".join(f'[ext_resource type="Resource" path="res://Data/Items/{p}.tres" id="gear_{p}"]\n' for p in pieces)
        subs = "".join(f'[sub_resource type="Resource" id="drop_{p}"]\nscript = ExtResource("{script}")\nItem = ExtResource("gear_{p}")\nChance = {chance}\nMin = 1\nMax = 1\n\n' for p in pieces)
        first = text.index("[ext_resource")
        text = text[:first] + refs + text[first:]
        text = text.replace("[resource]", subs + "[resource]", 1)
        text, done = re.subn(r"^(Loot = \[.*)\]$", lambda m: m[1] + "".join(f', SubResource("drop_{p}")' for p in pieces) + "]", text, flags=re.M)
        assert done == 1, beast
        write(f"Data/Monsters/{beast}.tres", text)

    catalog = read("Data/catalog.tres")
    catalog = re.sub(r'\[ext_resource [^\n]*id="eq\w_\w+"\]\n', "", catalog)
    catalog = re.sub(r', ExtResource\("eq\w_\w+"\)', "", catalog)
    catalog = re.sub(r"^GearSets = .*\n", "", catalog, flags=re.M)
    refs = ""
    for mark, folder, names, field in (("i", "Items", items, "Items"), ("w", "Weapons", weapons, "Weapons"), ("r", "Recipes", recipes, "Recipes")):
        refs += "".join(f'[ext_resource type="Resource" path="res://Data/{folder}/{n}.tres" id="eq{mark}_{n}"]\n' for n in names)
        catalog, done = re.subn(rf"^({field} = \[.*)\]$", lambda m: m[1] + "".join(f', ExtResource("eq{mark}_{n}")' for n in names) + "]", catalog, flags=re.M)
        assert done == 1, field
    refs += "".join(f'[ext_resource type="Resource" path="res://Data/Sets/{k}.tres" id="eqs_{k}"]\n' for k in SETS)
    first = catalog.index("[ext_resource")
    catalog = catalog[:first] + refs + catalog[first:].rstrip("\n") + "\nGearSets = [" + ", ".join(f'ExtResource("eqs_{k}")' for k in SETS) + "]\n"
    write("Data/catalog.tres", catalog)

    po = read("Locale/en.po")
    for fr, en in english.items():
        if f'msgid "{fr}"\n' in po:
            po = re.sub(rf'(msgid "{re.escape(fr)}"\nmsgstr )".*"', lambda m: m[1] + quote(en), po)
        else:
            po = po.rstrip("\n") + f'\n\n#: Tools/generer_equipement.py\nmsgid "{fr}"\nmsgstr "{en}"\n'
    write("Locale/en.po", po)
    print(f"{len(SETS)} ensembles, {len(items)} pièces, {len(weapons)} armes, {len(recipes)} recettes")


if __name__ == "__main__":
    main()
