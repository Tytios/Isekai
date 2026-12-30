"""Fabrique l'arbre de compétences et les pouvoirs : les 33 icônes (traits blancs, teintés par le jeu) et Data/skill_tree.tres.

Usage : python Tools/generer_competences.py   (à relancer après toute modification d'ici ; ne pas éditer le .tres)
"""
import os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ICONS = os.path.join(ROOT, "Assets", "Textures", "Skills")

# Effets : même ordre que l'énumération SkillEffect (Source/Isekai.Simulation/Progression/SkillTree.cs).
EFFECTS = ("Opening Critical KillPoints LastStand Combo Block Guard Counter StatusWard Survive FreeSteps SwapDiscount Momentum Heights KeptPoints "
           "Remedies MaxHp Finds WearCare Stamina Carry Luck Ambidexterity").split()

line = lambda d, w=4: f'<path d="{d}" fill="none" stroke="#fff" stroke-width="{w}" stroke-linecap="round" stroke-linejoin="round"/>'
fill = lambda d, a=1: f'<path d="{d}" fill="#fff" fill-opacity="{a}"/>'
SWORD = "M32 6 L36 14 V38 H28 V14 Z"

ART = {
    "premier_sang": fill("M32 8 C32 8 16 28 16 40 A16 16 0 0 0 48 40 C48 28 32 8 32 8 Z", .30) + line("M32 8 C32 8 16 28 16 40 A16 16 0 0 0 48 40 C48 28 32 8 32 8 Z") + line("M24 41 A8 8 0 0 0 31 48", 3),
    "oeil_vif": line("M6 32 C16 16 48 16 58 32 C48 48 16 48 6 32 Z") + fill("M32 23 L38 32 L32 41 L26 32 Z") + line("M32 6 V12 M14 11 L17 16 M50 11 L47 16", 3),
    "enchainement": line("M10 14 L26 32 L10 50") + line("M25 14 L41 32 L25 50") + fill("M40 14 L58 32 L40 50 L46 32 Z", .9),
    "curee": fill("M14 8 C22 22 22 40 12 56 C32 42 30 20 14 8 Z", .95) + fill("M30 6 C38 22 38 42 28 58 C48 42 46 20 30 6 Z", .75) + fill("M46 8 C53 22 53 38 44 52 C61 40 60 20 46 8 Z", .5),
    "dos_au_mur": line("M46 6 V58 M58 6 V58 M46 14 H58 M46 28 H58 M46 42 H58 M52 14 V28 M52 42 V56", 3) + fill("M34 32 L14 25 L18 32 L14 39 Z", 0) + line("M38 32 H12 M12 32 L20 24 M12 32 L20 40 M34 24 V40"),
    "ouverture": fill(SWORD) + line("M22 42 H42 M32 42 V56") + line("M14 10 L20 18 M50 10 L44 18 M8 28 H18 M56 28 H46", 3),
    "garde_haute": fill("M32 6 L54 14 V32 C54 46 42 54 32 58 C22 54 10 46 10 32 V14 Z", .22) + line("M32 6 L54 14 V32 C54 46 42 54 32 58 C22 54 10 46 10 32 V14 Z") + line("M20 28 L32 20 L44 28 M20 40 L32 32 L44 40", 3),
    "peau_dure": fill("M32 56 C10 40 8 28 8 22 A12 12 0 0 1 32 18 A12 12 0 0 1 56 22 C56 28 54 40 32 56 Z", .28) + line("M32 56 C10 40 8 28 8 22 A12 12 0 0 1 32 18 A12 12 0 0 1 56 22 C56 28 54 40 32 56 Z") + line("M18 26 L26 34 L32 26 L38 34 L46 26", 3),
    "riposte": line("M50 6 L30 26") + line("M50 58 L30 38") + fill("M58 58 L42 54 L53 43 Z") + line("M10 12 C22 20 22 44 10 52", 5) + line("M20 16 C29 24 29 40 20 48", 3),
    "bras_lourd": fill("M14 26 H46 L52 34 V48 L44 56 H20 L12 48 Z", .25) + line("M14 26 H46 L52 34 V48 L44 56 H20 L12 48 Z") + line("M22 26 V14 H30 V26 M30 26 V10 H38 V26 M38 26 V14 H46 V26", 3) + line("M20 40 H40", 3),
    "tete_froide": line("M32 6 V58 M9.500 19 L54.500 45 M54.500 19 L9.500 45") + line("M26 11 L32 17 L38 11 M26 53 L32 47 L38 53 M10 27 L18 24 L16 15 M54 37 L46 40 L48 49 M54 27 L46 24 L48 15 M10 37 L18 40 L16 49", 3),
    "encore_debout": fill("M32 5 A7 7 0 1 1 31.900 5 Z") + line("M32 22 V40 M18 30 L32 24 L46 30 M32 40 L22 56 M32 40 L42 56", 5) + line("M8 58 H56", 3),
    "main_leste": line("M10 22 H48 M38 10 L50 22 L38 34") + line("M54 42 H16 M26 30 L14 42 L26 54"),
    "elan": fill("M38 4 L14 36 H28 L24 60 L50 26 H35 Z", .3) + line("M38 4 L14 36 H28 L24 60 L50 26 H35 Z"),
    "pied_sur": line("M4 56 L24 24 L34 40 L42 30 L60 56 Z") + fill("M24 24 L31 35 L25 38 L19 33 Z") + line("M24 24 V6", 3) + fill("M24 6 L40 11 L24 16 Z"),
    "pas_de_cote": fill("M16 30 C8 30 9 12 17 10 C25 9 27 22 23 30 Z") + fill("M14 34 H23 C24 44 14 44 14 34 Z", .8) + fill("M44 44 C36 44 38 26 46 24 C54 23 55 36 51 44 Z") + fill("M42 48 H51 C52 58 42 58 42 48 Z", .8),
    "souffle_garde": line("M16 6 H48 M16 58 H48") + line("M20 6 C20 22 30 26 30 32 C30 38 20 42 20 58 M44 6 C44 22 34 26 34 32 C34 38 44 42 44 58") + fill("M26 18 H38 L32 27 Z") + fill("M24 55 L32 43 L40 55 Z"),
    "deux_armes": line("M12 8 L44 44 M36 50 L50 38 M45 45 L56 56") + line("M52 8 L20 44 M28 50 L14 38 M19 45 L8 56"),
    "ambidextre": fill("M30 40 C22 40 18 34 18 28 L10 6 L24 24 Z", .9) + fill("M34 40 C42 40 46 34 46 28 L54 6 L40 24 Z", .9) + line("M12 34 L26 46 M52 34 L38 46") + line("M24 44 L18 57 M40 44 L46 57", 6),
    "fouineur": line("M26 8 A18 18 0 1 0 26.100 8 Z", 5) + line("M39 39 L56 56", 7) + line("M17 24 A10 10 0 0 1 26 16", 3),
    "soigneux": fill("M12 10 H40 L48 18 V26 H12 Z", .3) + line("M12 10 H40 L48 18 V26 H12 Z") + line("M28 26 V56", 6) + line("M50 36 L54 32 M52 44 H58 M50 52 L54 56", 3),
    "bon_marcheur": line("M12 58 C4 44 34 44 30 32 C27 24 40 22 38 10") + line("M34 58 C34 46 52 42 46 30 C43 23 47 18 46 10") + line("M4 10 H60", 3) + fill("M18 3 L26 10 H10 Z", .7),
    "herboriste": fill("M54 8 C24 8 10 24 14 46 C36 52 54 38 54 8 Z", .28) + line("M54 8 C24 8 10 24 14 46 C36 52 54 38 54 8 Z") + line("M8 56 L40 22 M24 39 V27 M24 39 H36", 3),
    "dos_solide": fill("M14 24 C14 10 50 10 50 24 V54 H14 Z", .22) + line("M14 24 C14 10 50 10 50 24 V54 H14 Z") + line("M24 13 V6 H40 V13", 3) + line("M20 36 H44 V54 M20 36 V54 M28 36 V42 H36 V36", 3),
    "nez_creux": fill("M14 22 L24 10 H42 L52 22 L33 48 Z", .28) + line("M14 22 L24 10 H42 L52 22 L33 48 Z") + line("M14 22 H52 M24 10 L28 22 L33 48 L38 22 L42 10", 3) + line("M10 44 V54 M5 49 H15 M54 42 V50 M50 46 H58", 3),
}

BRANCHES = [  # nom, devise, couleur, sens horizontal, sens vertical (−1 : vers le haut)
    ("Lame", "Frapper le premier, et le dernier.", (1.0, .45, .42), 1, -1),
    ("Rempart", "Être encore là quand ils fatiguent.", (.50, .82, 1.0), -1, -1),
    ("Vent", "Ne jamais être où on t'attend.", (.45, .92, .72), 1, 1),
    ("Débrouille", "Faire beaucoup avec pas grand-chose.", (1.0, .80, .38), -1, 1),
]
# Place de chaque compétence dans une branche : la même figure, tournée quatre fois.
SPOTS = [(104, 62), (164, 168), (222, 66), (276, 178), (346, 84), (388, 222), (292, 6)]
NEEDS = [(), (0,), (0,), (1, 2), (2, 3), (3, 4), (2,)]
COSTS = [1, 1, 1, 2, 2, 3, 2]

NODES = {  # branche : (identifiant, nom, effet, valeur, ce que ça fait, un mot)
    0: [("premier_sang", "Premier sang", "Opening", 1, "+1 dégât à toutes tes cartes pendant le premier tour.", "Le combat commence quand tu le décides."),
        ("oeil_vif", "Œil vif", "Critical", 3, "+3 % de chance de coup critique.", "Il y a toujours un endroit où l'armure ferme mal."),
        ("enchainement", "Enchaînement net", "Combo", 1, "+1 dégât au coup offert par un enchaînement réussi.", "Un geste en appelle un autre."),
        ("curee", "Curée", "KillPoints", 1, "Un ennemi tombe sous tes coups : 1 PD te revient, une fois par tour.", "Au suivant."),
        ("dos_au_mur", "Dos au mur", "LastStand", 2, "+2 dégâts à toutes tes cartes quand il te reste moins de 30 % de tes PV.", "C'est justement là qu'il ne fallait pas te coincer."),
        ("ouverture", "Ouverture parfaite", "Opening", 1, "Encore +1 dégât à toutes tes cartes pendant le premier tour.", "Certains combats ne durent que le temps d'y entrer.")],
    1: [("garde_haute", "Garde haute", "Guard", 2, "Tu commences chaque combat avec 2 de parade.", "Le bouclier d'abord. Les politesses ensuite."),
        ("peau_dure", "Peau dure", "MaxHp", 3, "+3 PV maximum.", "À force de prendre des coups, on les connaît."),
        ("riposte", "Riposte", "Counter", 1, "+1 dégât quand tu contres après une parade parfaite.", "Rendre la monnaie, avec un pourboire."),
        ("bras_lourd", "Bras lourd", "Block", 1, "+1 de parade à chaque carte qui en donne.", "On ne pare pas avec les poignets. On pare avec le dos."),
        ("tete_froide", "Tête froide", "StatusWard", 1, "La première carte de statut de chaque combat n'a aucun effet sur toi.", "Peur, venin, crachat : tu as déjà vu tout ça."),
        ("encore_debout", "Encore debout", "Survive", 1, "Une fois par combat, un coup qui devait te tuer te laisse 1 PV.", "Pas aujourd'hui.")],
    2: [("main_leste", "Main leste", "SwapDiscount", 1, "Changer d'arme en combat coûte 1 PD de moins.", "La main sait où est la poignée."),
        ("pied_sur", "Pied sûr", "Heights", 1, "+1 dégât à tes cartes quand tu frappes de plus haut.", "Monter fatigue. Tomber sur quelqu'un, beaucoup moins."),
        ("elan", "Élan", "Momentum", 1, "+1 dégât au coup qui suit un changement d'arme.", "Le poids de l'une lance l'autre."),
        ("pas_de_cote", "Pas de côté", "FreeSteps", 1, "Ton premier pas de chaque tour ne coûte rien.", "Il suffit souvent d'un pas."),
        ("souffle_garde", "Souffle gardé", "KeptPoints", 1, "Tu gardes 1 PD de plus d'un tour à l'autre.", "Celui qui attend n'est pas en retard."),
        ("deux_armes", "Deux armes, un geste", "SwapDiscount", 1, "Changer d'arme en combat coûte encore 1 PD de moins.", "On ne voit plus laquelle a frappé."),
        ("ambidextre", "Ambidextre", "Ambidexterity", 1, "Une arme à une main dans chaque main. Ta deuxième attaque du tour coûte 1 PD de moins.", "La gauche en avait assez de regarder.")],
    3: [("fouineur", "Fouineur", "Finds", 1, "Une chose de plus à ramasser sur le terrain, à chaque combat.", "Une pierre, un bâton, du sable. Tout sert."),
        ("bon_marcheur", "Bon marcheur", "Stamina", 20, "Marcher et te battre te fatiguent 20 % de moins.", "Ce n'est pas la route qui est longue."),
        ("soigneux", "Soigneux", "WearCare", 30, "Tes armes et tes habits s'usent 30 % moins vite.", "Un coup de chiffon tous les soirs."),
        ("herboriste", "Main verte", "Remedies", 25, "Ce que tu prends à ta ceinture soigne 25 % de plus.", "Moins de poudre, plus de feuille."),
        ("dos_solide", "Dos solide", "Carry", 8, "Ton sac porte 8 kg de plus.", "Tu ne laisses plus rien derrière. C'est un problème."),
        ("nez_creux", "Nez creux", "Luck", 20, "20 % de chance en plus de trouver chaque butin.", "Regarder deux fois là où les autres regardent une fois.")],
}


# Les pouvoirs (§6.2 bis) : même ordre que l'énumération HeroPower, trois par trois.
POWERS = [
    ("premier_geste", "Premier geste", "Ta première attaque de chaque tour coûte 1 PD de moins.", "Le plus dur, c'est de commencer. Plus pour toi.", 0),
    ("contretemps", "Contretemps", "Une parade parfaite te rend 2 PD au tour suivant, une fois par tour.", "Merci pour l'élan.", 1),
    ("fil_droit", "Fil droit", "Tes attaques touchent aussi, au tiers, l'ennemi derrière la cible.", "Deux pour le prix d'un. Rangez-vous bien.", 2),
    ("main_lourde", "Main lourde", "Le bonus de dégâts de ton coup appuyé augmente de moitié.", "Ce n'est pas la main. C'est l'épaule.", 0),
    ("moisson", "Moisson", "Abattre un ennemi te rend 2 PV.", "Il ne s'en servait plus.", 3),
    ("muraille", "Muraille", "Un tiers de ta parade reste au tour suivant.", "Une brique après l'autre.", 1),
    ("troisieme_coup", "Troisième coup", "Ta troisième attaque du tour frappe encore, à moitié.", "Un, deux, trois. Quatre.", 0),
    ("sang_froid", "Sang-froid", "Sous le tiers de tes PV, tes attaques coûtent 1 PD de moins.", "C'est quand ça va mal que tu vois clair.", 1),
    ("onde", "Onde", "Une parade parfaite blesse de 2 tous les ennemis au contact.", "Reculez. Encore.", 2),
]
ART.update({
    "premier_geste": line("M32 58 A26 26 0 1 1 57 25") + line("M57 9 V26 H40") + fill("M35 14 L22 35 H31 L28 50 L43 29 H34 Z"),
    "contretemps": line("M18 8 H46 M18 56 H46 M22 8 C22 24 42 40 42 56 M42 8 C42 24 22 40 22 56") + fill("M26 52 L32 44 L38 52 Z") + line("M8 24 L4 32 L8 40 M56 24 L60 32 L56 40", 3),
    "fil_droit": line("M4 32 H50", 5) + fill("M46 20 L62 32 L46 44 Z") + line("M20 14 C26 24 26 40 20 50 M36 14 C42 24 42 40 36 50", 3),
    "main_lourde": fill("M12 6 H52 V28 H12 Z", .3) + line("M12 6 H52 V28 H12 Z") + line("M32 28 V44", 6) + line("M10 56 L22 48 M54 56 L42 48 M32 58 V52"),
    "moisson": line("M14 58 L38 20", 5) + fill("M20 14 C38 2 58 12 58 34 C50 22 38 18 24 24 Z") + fill("M42 40 C36 48 34 52 34 55 A8 8 0 0 0 50 55 C50 52 48 48 42 40 Z", .8),
    "muraille": line("M6 14 H58 V54 H6 Z M6 27 H58 M6 41 H58 M24 14 V27 M42 14 V27 M15 27 V41 M33 27 V41 M50 27 V41 M24 41 V54 M42 41 V54"),
    "troisieme_coup": line("M12 8 L6 56 M27 8 L21 56", 4) + line("M44 6 L36 58", 7) + line("M58 8 L51 56", 7),
    "sang_froid": fill("M32 6 C32 6 14 28 14 41 A18 18 0 0 0 50 41 C50 28 32 6 32 6 Z", .3) + line("M32 6 C32 6 14 28 14 41 A18 18 0 0 0 50 41 C50 28 32 6 32 6 Z") + line("M32 28 V52 M22 34 L42 46 M42 34 L22 46", 3),
    "onde": fill("M32 22 L41 27 V37 L32 42 L23 37 V27 Z") + line("M32 12 L49 22 V42 L32 52 L15 42 V22 Z", 3) + line("M32 2 L58 17 V47 L32 62 L6 47 V17 Z", 2),
})


def main():
    os.makedirs(ICONS, exist_ok=True)
    for name, art in ART.items():
        with open(os.path.join(ICONS, name + ".svg"), "w", encoding="utf-8", newline="\n") as f:
            f.write(f'<svg xmlns="http://www.w3.org/2000/svg" width="128" height="128" viewBox="0 0 64 64">{art}</svg>\n')
    ids = [n[0] for b in range(4) for n in NODES[b]]
    assert sorted(ids + [p[0] for p in POWERS]) == sorted(ART) and len(set(ids)) == 25
    out = ['[gd_resource type="Resource" script_class="SkillTreeResource" format=3]', "",
           '[ext_resource type="Script" path="res://Scripts/Data/SkillTreeResource.cs" id="tree"]', '[ext_resource type="Script" path="res://Scripts/Data/SkillBranchResource.cs" id="branch"]',
           '[ext_resource type="Script" path="res://Scripts/Data/SkillNodeResource.cs" id="node"]', '[ext_resource type="Script" path="res://Scripts/Data/PowerResource.cs" id="power"]']
    out += [f'[ext_resource type="Texture2D" path="res://Assets/Textures/Skills/{i}.svg" id="i_{i}"]' for i in ids + [p[0] for p in POWERS]]
    text = lambda s: '"' + s.replace('"', '\\"') + '"'
    for b, (name, motto, color, sx, sy) in enumerate(BRANCHES):
        out += ["", f'[sub_resource type="Resource" id="b{b}"]', 'script = ExtResource("branch")', f"Name = {text(name)}", f"Motto = {text(motto)}", f"Ink = Color({color[0]}, {color[1]}, {color[2]}, 1)", f"Way = Vector2({sx}, {sy})"]
        for k, (i, label, effect, amount, does, word) in enumerate(NODES[b]):
            out += ["", f'[sub_resource type="Resource" id="{i}"]', 'script = ExtResource("node")', f'Id = "{i}"', f"Name = {text(label)}", f"Branch = {b}", f"Cost = {COSTS[k]}",
                    "Requires = PackedStringArray(" + ", ".join(f'"{NODES[b][n][0]}"' for n in NEEDS[k]) + ")", f"Effect = {EFFECTS.index(effect)}", f"Amount = {amount}",
                    f"Text = {text(does)}", f"Word = {text(word)}", f'Icon = ExtResource("i_{i}")', f"Spot = Vector2({SPOTS[k][0] * sx}, {SPOTS[k][1] * sy})", f"IsCrown = {'true' if k == 5 else 'false'}"]
    for k, (i, label, does, word, b) in enumerate(POWERS):
        r, g, bl = BRANCHES[b][2]
        out += ["", f'[sub_resource type="Resource" id="{i}"]', 'script = ExtResource("power")', f"Power = {1 << k}", f"Name = {text(label)}", f"Text = {text(does)}", f"Word = {text(word)}",
                f'Icon = ExtResource("i_{i}")', f"Ink = Color({r}, {g}, {bl}, 1)"]
    out += ["", "[resource]", 'script = ExtResource("tree")', "Branches = [" + ", ".join(f'SubResource("b{b}")' for b in range(4)) + "]", "Nodes = [" + ", ".join(f'SubResource("{i}")' for i in ids) + "]", "Powers = [" + ", ".join(f'SubResource("{p[0]}")' for p in POWERS) + "]", ""]
    with open(os.path.join(ROOT, "Data", "skill_tree.tres"), "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(out))
    print(f"{len(ids)} compétences, {sum(COSTS[k] for b in range(4) for k in range(len(NODES[b])))} points en tout")


main()
