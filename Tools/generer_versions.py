"""Fabrique les deux versions entre lesquelles une carte bien entraînée choisit (Data/Cards/*_a.tres et *_b.tres).

Usage : python Tools/generer_versions.py   (à relancer après toute modification d'ici ; ne pas éditer les .tres produits)

Une version repart du niveau 1 : ses valeurs valent donc à peu près celles de la carte d'origine au niveau 3.
"""
import os
import re

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CARDS = os.path.join(ROOT, "Data", "Cards")
LEVEL = 3  # niveau de carte où le choix s'ouvre


def hit(amount, step=1, pierce=False, hits=1):
    return ("DamageEffectResource", {"Amount": amount, "AmountPerLevel": step, "IgnoresBlock": pierce, "Hits": hits})


def area(amount, shape, step=1, radius=1, pierce=False):
    return ("AreaDamageEffectResource", {"Amount": amount, "AmountPerLevel": step, "Shape": shape, "Radius": radius, "IgnoresBlock": pierce})


AROUND_ME, AROUND_TARGET, ARC, LINE = 0, 1, 2, 3
FIRE, ICE = 1, 2
block = lambda amount, step=1: ("BlockEffectResource", {"Amount": amount, "AmountPerLevel": step})
later = lambda amount: ("PrepareStrikeEffectResource", {"Amount": amount})
push = lambda cells=1: ("PushEffectResource", {"Distance": cells})
brace = lambda amount: ("BraceEffectResource", {"Amount": amount})
charge = lambda amount, bonus: ("ChargeEffectResource", {"Amount": amount, "BonusPerCell": bonus})
current = lambda amount, step=1: ("CurrentEffectResource", {"Amount": amount, "AmountPerLevel": step})
ground = lambda kind, radius: ("GroundEffectResource", {"Kind": kind, "Radius": radius})
status = lambda card, count=1: ("AddStatusCardEffectResource", {"StatusCard": card, "Destination": 0, "Count": count})
heal = lambda amount: ("HealEffectResource", {"Amount": amount})
cure = lambda count: ("CureStatusEffectResource", {"Count": count})

UNTIL = "jusqu'à ton prochain tour"
SELF = {"Targeting": 1, "MinRange": 0, "MaxRange": 0}

# carte d'origine : (nom, texte, effets, ce qui change d'autre) deux fois.
VERSIONS = {
    "sword_straight_strike": [
        ("Taille large", "La lame balaie tout ce qui est devant.\n{dmg} dégâts à la cible et à ceux qui se tiennent à côté d'elle.", [area(5, ARC)], {}),
        ("Taille franche", "Un coup qui passe là où la garde s'ouvre.\n{dmg} dégâts au contact, ignore la parade.", [hit(5, pierce=True)], {})],
    "sword_backhand": [
        ("Revers tournant", "Un tour complet, lame tendue : {dmg} dégâts à TOUS les ennemis autour de toi.", [area(7, AROUND_ME)], SELF),
        ("Revers renversant", "Tout le poids du corps dans le revers.\n{dmg} dégâts au contact. Repousse de {push} cases.", [hit(9, 2), push(2)], {})],
    "sword_lunge": [
        ("Longue fente", "Un pas de plus, le bras de plus.\n{dmg} dégâts à 2 ou 3 cases.", [hit(6)], {"MaxRange": 3}),
        ("Fente basse", "Au ras du sol.\n{dmg} dégâts à 2 cases et impose le statut Entrave.", [hit(5), status("status_hobble")], {})],
    "sword_prepared_strike": [
        ("Coup d'allonge", "Au début de ton prochain tour, frappe pour {dmg} dégâts si la cible est encore à 1 ou 2 cases : difficile d'y échapper.", [later(12)], {"MaxRange": 2}),
        ("Coup magistral", "Au début de ton prochain tour, frappe pour {dmg} dégâts si la cible est encore au contact.", [later(18)], {"Cost": 7})],
    "sword_parry": [
        ("Parade vive", "Un simple tour de poignet.\nAbsorbe {block} dégâts " + UNTIL + ".", [block(6)], {"Cost": 2}),
        ("Haute garde", "Bien campé sur tes jambes.\nAbsorbe {block} dégâts " + UNTIL + ".", [block(11, 2)], {"Cost": 4})],
    "axe_chop": [
        ("Coup fendant", "Le fer passe à travers la garde.\n{dmg} dégâts au contact, ignore la parade.", [hit(8, 2, True)], {}),
        ("Coup de bûcheron", "Comme sur un vieux chêne.\n{dmg} dégâts au contact.", [hit(13, 2)], {"Cost": 6})],
    "axe_cleave": [
        "axe_whirlwind",
        ("Grand fauchage", "Un arc qui fait le vide : {dmg} dégâts à la cible et à ceux qui se tiennent à côté d'elle. Repousse la cible de {push} case.", [area(6, ARC), push()], {})],
    "axe_split": [
        ("Fend-la-ligne", "{dmg} dégâts qui traversent la parade, à la cible et à ceux qui se tiennent à côté d'elle.", [area(7, ARC, 2, pierce=True)], {}),
        ("Brise-garde", "{dmg} dégâts qui traversent la parade. Repousse de {push} cases.", [hit(9, 2, True), push(2)], {})],
    "axe_prepared": [
        ("Hache suspendue", "Au début de ton prochain tour, abats la hache pour {dmg} dégâts si la cible est encore à 1 ou 2 cases.", [later(15)], {"MaxRange": 2}),
        ("Dernier mot", "Au début de ton prochain tour, abats la hache pour {dmg} dégâts si la cible est encore au contact.", [later(23)], {"Cost": 8})],
    "axe_guard": [
        ("Manche qui repousse", "Absorbe {block} dégâts " + UNTIL + " et repousse de {push} case les ennemis au contact.", [block(5), push()], {"Cost": 4}),
        ("Garde de fer", "Le fer devant, les épaules derrière.\nAbsorbe {block} dégâts " + UNTIL + ".", [block(11, 2)], {"Cost": 4})],
    "axe_charge": [
        ("Longue ruée", "Fonce en ligne droite sur une cible à 2 à 6 cases : {dmg} dégâts, plus 1 par case d'élan. Repousse de {push} case.", [charge(5, 1), push()], {"MaxRange": 6}),
        ("Ruée du taureau", "Fonce en ligne droite sur une cible à 2 à 4 cases : {dmg} dégâts, plus 2 par case d'élan. Repousse de {push} cases.", [charge(4, 2), push(2)], {})],
    "lance_thrust": [
        ("Longue pointe", "La main au bout de la hampe.\n{dmg} dégâts à 2 ou 3 cases.", [hit(6)], {"MaxRange": 3}),
        ("Pointe d'aiguille", "Un fer étroit trouve toujours le jour d'une garde.\n{dmg} dégâts à 2 cases, ignore la parade.", [hit(7, pierce=True)], {})],
    "lance_shaft": [
        ("Bourrade", "Tout le corps derrière le bois.\n{dmg} dégâts au contact. Repousse de {push} cases.", [hit(3), push(2)], {}),
        ("Hampe dans les jambes", "Qui tombe ne suit plus.\n{dmg} dégâts au contact et impose le statut Entrave. Repousse de {push} case.", [hit(3), status("status_hobble"), push()], {})],
    "lance_skewer": [
        ("Enfilade", "{dmg} dégâts à tous ceux qui se tiennent sur la ligne, jusqu'à 3 cases.", [area(6, LINE, radius=3)], {"MaxRange": 3}),
        ("Percée", "{dmg} dégâts qui traversent la parade, à la cible et à qui se tient sur la même ligne, à 1 ou 2 cases.", [area(7, LINE, radius=2, pierce=True)], {})],
    "lance_brace": [
        ("Herse", "Le corps bien à l'abri derrière la pointe. Absorbe {block} dégâts.\nJusqu'à ton prochain tour, le premier ennemi qui approche à 2 cases reçoit {dmg} dégâts et s'arrête net.", [brace(10), block(3)], {}),
        ("Pied ferme", "Tu ne bougeras pas. Lui non plus.\nJusqu'à ton prochain tour, le premier ennemi qui approche à 2 cases reçoit {dmg} dégâts et s'arrête net.", [brace(17)], {"Cost": 4})],
    "lance_ring": [
        ("Moulinet large", "La hampe tenue par le bout.\n{dmg} dégâts à tous les ennemis à 2 cases et moins.", [area(6, AROUND_ME, radius=2)], {}),
        ("Coup de balai", "{dmg} dégâts à tous les ennemis au contact. Les repousse de {push} cases.", [area(5, AROUND_ME), push(2)], {})],
    "lance_prepared": [
        ("Fer patient", "Au début de ton prochain tour, porte un coup de {dmg} dégâts si la cible est encore à 3 cases ou moins : difficile d'y échapper.", [later(12)], {"MinRange": 1}),
        ("Coup de rempart", "Au début de ton prochain tour, porte un coup de {dmg} dégâts si la cible est encore à 2 ou 3 cases.", [later(18)], {"Cost": 7})],
    "bow_shot": [
        ("Tir perçant", "Une pointe étroite, une corde bien tendue.\n{dmg} dégâts, portée 2 à 4, ignore la parade.", [hit(5, pierce=True)], {}),
        ("Tir lointain", "Le temps de voir venir.\n{dmg} dégâts, portée 2 à 6.", [hit(5)], {"MaxRange": 6})],
    "bow_quick_shot": [
        ("Double décoche", "Deux flèches entre deux doigts.\nDeux fois {dmg} dégâts, portée 1 à 3.", [hit(2, hits=2)], {"Cost": 3}),
        ("Tir du bout des doigts", "À peine vu, déjà parti.\n{dmg} dégâts, portée 1 à 5.", [hit(4)], {"MaxRange": 5})],
    "bow_aimed_shot": [
        ("Œil de faucon", "Au début de ton prochain tour, la flèche part pour {dmg} dégâts si la cible est encore à portée (2 à 8) : elle n'ira pas loin.", [later(14)], {"MaxRange": 8}),
        ("Flèche lourde", "Au début de ton prochain tour, la flèche part pour {dmg} dégâts si la cible est encore à portée (2 à 5).", [later(17)], {"Cost": 6})],
    "bow_volley": [
        ("Averse", "Le ciel se couvre de traits.\n{dmg} dégâts à la cible et à tous les ennemis autour d'elle, portée 3 à 6.", [area(6, AROUND_TARGET)], {"Cost": 6}),
        ("Flèches de feu", "Une salve enflammée.\n{dmg} dégâts, portée 3 à 6. L'herbe prend feu sous la cible.", [hit(8, 2), ground(FIRE, 0)], {"Cost": 6})],
    "bow_strike": [
        ("Revers d'arc", "Le bois claque, l'ennemi recule.\n{dmg} dégâts au contact. Repousse de {push} cases.", [hit(4), push(2)], {}),
        ("Croche-pied", "Le bois dans les jambes.\n{dmg} dégâts au contact et impose le statut Entrave.", [hit(3), status("status_hobble")], {"Cost": 3})],
    "bow_dodge": [
        ("Roulade", "Une roulade, et te revoilà debout.\nAbsorbe {block} dégâts " + UNTIL + ".", [block(4)], {"Cost": 1}),
        ("Repli", "Tu ne laisses que ta poussière.\nAbsorbe {block} dégâts " + UNTIL + ".", [block(9)], {"Cost": 3})],
    "dagger_stab": [
        ("Piqûre fine", "Juste là où il faut.\n{dmg} dégâts au contact. Plus de chances de coup critique.", [hit(4)], {"CritBonus": 20}),
        ("Piqûre traversante", "La lame glisse derrière la garde.\n{dmg} dégâts au contact, ignore la parade.", [hit(4, pierce=True)], {})],
    "dagger_flurry": [
        ("Tempête de lames", "Quatre coups d'affilée de {dmg} dégâts : quatre chances de coup critique.", [hit(2, hits=4)], {"Cost": 5}),
        ("Rafale traversante", "Trois coups d'affilée de {dmg} dégâts, qui ignorent la parade.", [hit(2, pierce=True, hits=3)], {})],
    "dagger_backstab": [
        ("Coup de l'ombre", "{dmg} dégâts au contact. Deux chances sur trois et plus de coup critique.", [hit(6)], {"CritBonus": 55}),
        ("Coup qui glace", "Il ne t'a pas entendu venir.\n{dmg} dégâts au contact et impose le statut Peur. Souvent critique.", [hit(5), status("status_fear")], {"CritBonus": 30})],
    "dagger_poison": [
        ("Venin tenace", "{dmg} dégâts et impose deux fois le statut Venin.", [hit(2), status("status_venom", 2)], {"Cost": 4}),
        ("Venin engourdissant", "{dmg} dégâts et impose les statuts Venin et Engourdissement.", [hit(3), status("status_venom"), status("status_chill")], {"Cost": 5})],
    "dagger_throw": [
        ("Long lancer", "{dmg} dégâts, de 2 à 5 cases.", [hit(4)], {"MaxRange": 5}),
        ("Éventail de lames", "Une poignée d'un coup : {dmg} dégâts à la cible et à tous les ennemis autour d'elle, de 2 à 3 cases.", [area(3, AROUND_TARGET)], {"Cost": 3})],
    "dagger_dodge": [
        ("Feinte", "Il frappe là où tu étais.\nAbsorbe {block} dégâts.", [block(9)], {"Cost": 2}),
        ("Pas de chat", "Absorbe {block} dégâts et retire {cure} statut de ta main.", [block(4), cure(1)], {})],
    "dagger_parry": [
        ("Garde vive", "Un battement de lame.\nAbsorbe {block} dégâts.", [block(7)], {"Cost": 2}),
        ("Garde croisée", "Les deux lames en croix.\nAbsorbe {block} dégâts.", [block(12, 2)], {"Cost": 4})],
    "dagger_twin": [
        ("Lames en ciseaux", "Deux coups croisés de {dmg} dégâts, qui ignorent la parade.", [hit(4, pierce=True, hits=2)], {}),
        ("Danse des lames", "Trois coups enchaînés de {dmg} dégâts.", [hit(3, hits=3)], {"Cost": 5})],
    "staff_strike": [
        ("Coup de pointe", "Le bout ferré dans le ventre.\n{dmg} dégâts au contact. Repousse de {push} cases.", [hit(5), push(2)], {}),
        ("Moulinet", "{dmg} dégâts à la cible et à ceux qui se tiennent à côté d'elle.", [area(4, ARC)], {})],
    "staff_sweep": [
        ("Grand cercle", "Personne ne reste près de toi : {dmg} dégâts à TOUS les ennemis autour de toi, repoussés de {push} case.", [area(4, AROUND_ME), push()], SELF),
        ("Balayage bas", "{dmg} dégâts à la cible et à ceux qui se tiennent à côté d'elle. La cible reçoit le statut Entrave.", [area(4, ARC), status("status_hobble")], {})],
    "staff_guard": [
        ("Cercle de garde", "Absorbe {block} dégâts " + UNTIL + " et repousse de {push} case les ennemis au contact.", [block(7), push()], {"Cost": 4}),
        ("Garde sereine", "Tu respires.\nAbsorbe {block} dégâts et retire {cure} statut de ta main.", [block(7), cure(1)], {})],
    "shield_bash": [
        ("Choc sourd", "En plein casque.\n{dmg} dégâts au contact et impose le statut Engourdissement.", [hit(5), status("status_chill")], {}),
        ("Boutoir", "Un pas, puis tout le reste.\n{dmg} dégâts au contact. Repousse de {push} cases.", [hit(6), push(3)], {})],
    "shield_wall": [
        ("Muraille", "Rien ne passe.\nAbsorbe {block} dégâts " + UNTIL + ".", [block(15, 2)], {"Cost": 5}),
        ("Rempart prompt", "Derrière ton bouclier avant même d'y penser.\nAbsorbe {block} dégâts " + UNTIL + ".", [block(9)], {"Cost": 3})],
    "shield_raise": [
        ("Bouclier haut", "Bien planté, bien couvert.\nAbsorbe {block} dégâts.", [block(9)], {"Cost": 2}),
        ("À l'abri", "Une seconde de répit.\nAbsorbe {block} dégâts et retire {cure} statut de ta main.", [block(4), cure(1)], {})],
    "magic_bolt": [
        ("Traits jumeaux", "Deux éclairs coup sur coup.\nDeux fois {dmg} dégâts jusqu'à 4 cases.", [hit(3, hits=2)], {"Cost": 5}),
        ("Trait lointain", "Il file jusqu'à l'horizon.\n{dmg} dégâts jusqu'à 7 cases.", [hit(5)], {"MaxRange": 7})],
    "magic_fireball": [
        ("Brasier", "{dmg} dégâts à la cible et à tous les ennemis autour d'elle. La cible prend feu, et l'herbe tout autour.",
         [area(6, AROUND_TARGET, 2), status("status_burn"), ground(FIRE, 1)], {}),
        ("Pluie de feu", "{dmg} dégâts à tous les ennemis à 2 cases de la cible et moins. L'herbe prend feu sous elle.",
         [area(6, AROUND_TARGET, 2, 2), ground(FIRE, 0)], {"ManaCost": 5})],
    "magic_frost": [
        ("Étreinte du givre", "{dmg} dégâts jusqu'à 4 cases et engourdit deux fois : la cible ne va plus nulle part. Gèle le sol et l'eau autour.",
         [hit(3), status("status_chill", 2), ground(ICE, 1)], {"ManaCost": 3}),
        ("Pieu de glace", "{dmg} dégâts jusqu'à 5 cases, ignore la parade. Gèle le sol sous la cible.", [hit(7, 2, True), ground(ICE, 0)], {"MaxRange": 5})],
    "magic_lightning": [
        ("Foudre fourchue", "{dmg} dégâts à la cible et à tous les ennemis autour d'elle. Dans l'eau, le courant fait {current} dégâts de plus, alliés compris.",
         [area(5, AROUND_TARGET), current(4)], {"ManaCost": 3}),
        ("Orage captif", "{dmg} dégâts jusqu'à 6 cases. Dans l'eau ou sous la pluie, le courant fait {current} dégâts à tous ceux qui touchent la même, alliés compris.",
         [hit(5), current(8, 2)], {"MaxRange": 6})],
    "magic_mend": [
        ("Grand souffle", "Rend {heal} PV. Une seule fois par combat.", [heal(12)], {"ManaCost": 4}),
        ("Souffle clair", "Rend {heal} PV et retire {cure} statuts de ta main. Une seule fois par combat.", [heal(7), cure(2)], {})],
    "magic_ward": [
        ("Égide repoussante", "Une coque de lumière absorbe {block} dégâts et repousse de {push} case les ennemis au contact.", [block(7), push()], {}),
        ("Grande égide", "Une coque de lumière absorbe {block} dégâts " + UNTIL + ".", [block(14, 2)], {"ManaCost": 3, "Cost": 4})],
}

KEPT = ("Kind", "Family", "Targeting", "Cost", "ManaCost", "MinRange", "MaxRange", "RequiresLineOfSight", "EndsTurn", "ExhaustOnPlay",
        "CritBonus", "AnimationName", "DelayedAnimationName", "Strike")


def read(path):
    with open(path, encoding="utf-8", newline="") as file:
        return file.read().replace("\r\n", "\n")


def write(path, text):
    with open(path, "w", encoding="utf-8", newline="\n") as file:
        file.write(text)


def quoted(value):
    if isinstance(value, bool):
        return "true" if value else "false"
    return '"' + value.replace("\n", "\\n") + '"' if isinstance(value, str) else str(value)


def build(base, text, letter, name, words, effects, changes):
    head, body = text.split("\n[resource]\n")
    known = dict(re.findall(r'^(\w+) = (.*)$', body, re.M))
    art = known["Illustration"].split('"')[1]
    art_path = re.search(r'path="([^"]+)" id="%s"' % re.escape(art), head).group(1)
    external, inner, ids = [("Texture2D", art_path), ("Script", "res://Scripts/Data/CardResource.cs")], [], []

    def ref(kind, path):
        if (kind, path) not in external:
            external.append((kind, path))
        return f'ExtResource("r{external.index((kind, path))}")'

    for i, (script, values) in enumerate(effects):
        lines = [f'[sub_resource type="Resource" id="s{i}"]', f'script = {ref("Script", f"res://Scripts/Data/{script}.cs")}']
        for key, value in values.items():
            lines.append(f'{key} = {ref("Resource", f"res://Data/Cards/{value}.tres") if key == "StatusCard" else quoted(value)}')
        inner.append("\n".join(lines))
        ids.append(f'SubResource("s{i}")')

    fields = {key: known[key] for key in KEPT if key in known} | {key: quoted(value) for key, value in changes.items()}
    lines = ["[resource]", 'script = ExtResource("r1")', 'Illustration = ExtResource("r0")', f'Id = "{base}_{letter}"', f'Name = "{name}"',
             f'Description = {quoted(words)}', *(f"{key} = {value}" for key, value in fields.items()), f'Effects = [{", ".join(ids)}]',
             f'Origin = "{base}"', f'Path = {1 if letter == "a" else 2}']
    write(os.path.join(CARDS, f"{base}_{letter}.tres"), "\n\n".join([
        '[gd_resource type="Resource" script_class="CardResource" format=3]',
        "\n".join(f'[ext_resource type="{kind}" path="{path}" id="r{i}"]' for i, (kind, path) in enumerate(external)),
        *inner, "\n".join(lines)]) + "\n")
    return f"{base}_{letter}"


def link(base, text, targets):
    """Réécrit les branches de la carte d'origine (relançable : l'ancien lien est retiré d'abord)."""
    text = re.sub(r'\[ext_resource type="Resource" path="[^"]+" id="v\d"\]\n', "", text)
    text = re.sub(r"^(EvolutionLevel|Evolutions) = .*\n", "", text, flags=re.M)
    first = text.index("[ext_resource")
    lines = "".join(f'[ext_resource type="Resource" path="res://Data/Cards/{target}.tres" id="v{i}"]\n' for i, target in enumerate(targets))
    text = text[:first] + lines + text[first:]
    write(os.path.join(CARDS, f"{base}.tres"), text.rstrip("\n") + f'\nEvolutionLevel = {LEVEL}\nEvolutions = [{", ".join(f"""ExtResource("v{i}")""" for i in range(len(targets)))}]\n')


for card, versions in VERSIONS.items():
    source = read(os.path.join(CARDS, f"{card}.tres"))
    link(card, source, [v if isinstance(v, str) else build(card, source, "ab"[i], *v) for i, v in enumerate(versions)])
print(f"{len(VERSIONS)} cartes à deux versions")
