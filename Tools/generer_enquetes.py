"""Écrit les enquêtes de la guilde et le fil du premier chapitre dans Data/Story (textes de Claude, à corriger par l'auteur).

Un fichier .tres d'histoire fait quatre cents lignes : ici, chaque enquête tient en une page, qu'on relit et corrige d'un trait.
    python Tools/generer_enquetes.py
"""
import json
import os

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
PROPS = "res://Assets/Models/Generated/"


def text(value):
    return json.dumps(value, ensure_ascii=False)


class File:
    """Un .tres en cours d'écriture : ses fichiers liés, puis ses morceaux, chacun écrit une fois."""

    def __init__(self):
        self.ext, self.sub = {}, []

    def link(self, path, kind="Resource"):
        kind = "Script" if path.endswith(".cs") else "PackedScene" if path.endswith(".glb") else "Texture2D" if path.endswith(".png") else kind
        return f'ExtResource("{self.ext.setdefault((path, kind), f"e{len(self.ext)}")}")'

    def script(self, name):
        return self.link(f"res://Scripts/Data/{name}.cs")

    def part(self, cls, **fields):
        key = f"s{len(self.sub) + 1}"
        self.sub.append(f'[sub_resource type="Resource" id="{key}"]\nscript = {self.script(cls)}\n' + self.fields(fields))
        return f'SubResource("{key}")'

    @staticmethod
    def fields(fields):
        return "".join(f"{k} = {v}\n" for k, v in fields.items() if v not in (None, '""', "PackedStringArray()", "0"))

    def many(self, cls, items):
        return f"Array[{self.script(cls)}]([{', '.join(items)}])"

    def save(self, path, cls, **fields):
        body = f"[resource]\nscript = {self.script(cls)}\n" + self.fields(fields)
        head = f'[gd_resource type="Resource" script_class="{cls}" format=3]\n\n'
        head += "".join(f'[ext_resource type="{kind}" path="{p}" id="{key}"]\n' for (p, kind), key in self.ext.items())
        with open(os.path.join(ROOT, path), "w", encoding="utf8", newline="\n") as out:
            out.write(head + "\n" + "\n".join(self.sub) + "\n" + body)


def words(items):
    return f"PackedStringArray({', '.join(text(i) for i in items)})"


def scene(f, title, prompt, bearing, distance, props, people=(), said=""):
    """Un endroit : props = (modèle, x, y, angle), people = (tenue, x, y, angle)."""
    stage = f.part("EncounterResource", Id='"story"', Title=text(title), Prompt=text(prompt), Text=text(said),
                   Props=f"Array[PackedScene]([{', '.join(f.link(PROPS + p[0] + '.glb') for p in props)}])",
                   PropSpots=f"Array[Vector3]([{', '.join(f'Vector3({p[1]}, {p[2]}, {p[3]})' for p in props)}])",
                   People=f.many("UnitVisualResource", [f.link(f"res://Data/Villagers/Visuals/{p[0]}.tres") for p in people]),
                   PeopleSpots=f"Array[Vector3]([{', '.join(f'Vector3({p[1]}, {p[2]}, {p[3]})' for p in people)}])")
    return f.part("StorySceneResource", Stage=stage, Bearing=bearing, Distance=distance)


def choice(f, id, label, hint, reply, note, next="", after=(), **more):
    more = {k: (f.link(v) if isinstance(v, str) else v) for k, v in more.items()}
    return f.part("StoryChoiceResource", Id=text(id), Label=text(label), Hint=text(hint), Reply=text(reply), Note=text(note), Next=text(next), After=words(after), **more)


def lead(f, id, goal, said, note, who="", topic="", where=None, after=()):
    return f.part("StoryLeadResource", Id=text(id), Goal=text(goal), Villager=text(who), Topic=text(topic), Scene=where and scene(f, *where), Text=text(said), Note=text(note), After=words(after))


def step(f, id, goal, said, choices, who="", topic="", leads=(), enough=0, waiting="", dungeon="", floor=0, prompt=""):
    return f.part("StoryStepResource", Id=text(id), Goal=text(goal), Villager=text(who), Topic=text(topic), Text=text(said), Waiting=text(waiting),
                  Dungeon=text(dungeon), Floor=floor, Prompt=text(prompt),
                  Leads=f.many("StoryLeadResource", leads) if leads else None, Enough=enough, Choices=f.many("StoryChoiceResource", choices))


def echo(f, chosen, who, *lines):
    return f.part("StoryEchoResource", Choice=text(chosen), Villager=text(who), Lines=words(lines))


def tale(f, id, title, rank, village, whispers, steps, echoes, **more):
    f.save(f"Data/Story/{id}.tres", "TaleResource", Id=text(id), Title=text(title), MinRank=rank, Village=text(village), Whispers=words(whispers),
           Steps=f.many("StoryStepResource", steps), Echoes=f.many("StoryEchoResource", echoes), **more)


def inquiry(id, title, rank, village, client, whisper, brief, take, trail_goal, waiting, leads, verdict, choices, echoes):
    """Une enquête de guilde : le client explique, on suit les pistes dans l'ordre qu'on veut, on revient donner un nom."""
    f = File()
    first = step(f, "brief", brief[0], brief[1], [choice(f, *take, next="trail")], who=client, topic=brief[2])
    trail = step(f, "trail", trail_goal, verdict, [choice(f, *c[0], **c[1]) for c in choices], who=client, topic="DONNER UN NOM",
                 leads=[lead(f, *l[0], **l[1]) for l in leads], enough=3, waiting=waiting)
    # On accepte un contrat à un rang d'écart : l'histoire s'ouvre dès ce rang-là.
    tale(f, id, title, max(0, rank - 1), village, [whisper], [first, trail], [echo(f, *e) for e in echoes], IsPosted="true")


# ───────────────────────────── L'oie du maire (la Croisée, F) ─────────────────────────────

inquiry(
    "goose", "L’oie du maire", 0, "croisee", "firmin",
    "« Le maire interroge tout le monde pour une oie. Il s’est interrogé aussi. Il s’est cru. »",
    ("Demander à Firmin ce qui a disparu", "« Mon oie du banquet. Blanche, grasse, méfiante. Quatre personnes ont la clé de l’enclos. J’ai la cinquième, mais je me suis interrogé : ce n’est pas moi. »", "L’OIE DU MAIRE"),
    ("accept_goose", "LES NOMS ?", "« Qui a la clé ? »", "« Marthe, Bram, Corvin, Aubrée. Commence par l’enclos, à la sortie. Et sois discret. » Tout le marché a entendu.", "Le maire a perdu son oie. Quatre clés : Marthe, Bram, Corvin, Aubrée."),
    "Trouver qui a pris l’oie, puis le dire à Firmin", "« Alors ? Un nom ! … Tu n’as pas interrogé grand monde. Moi, au moins, j’ai fini. »",
    [
        (("pen", "Regarder l’enclos", "La porte est fermée à clé. Pas une plume par terre. Dans l’auge, du pain trempé. Tu renifles : de la bière.", "L’enclos : fermé à clé, sans bagarre. L’oie a eu droit à du pain trempé dans la bière."),
         dict(where=("L’enclos vide", "regarder l’enclos", 40, 6, [("props/crate", 0, 0, 10), ("props/sack", 1.1, .5, 40), ("gather/fallen_logs", -1.6, .7, 80)]))),
        (("ask_marthe", "Parler à Marthe", "« La prendre ? Je devais la rôtir ! J’ai servi des navets à la place. Tu as déjà vu un banquet regarder des navets ? »", "Marthe voulait cette oie au four. Sa disparition lui a coûté un banquet."), dict(who="marthe", topic="L’OIE")),
        (("ask_corvin", "Parler à Corvin", "Une plume blanche dépasse de sa manche. « Pour écrire. Je les ramasse. Elle les perd sans qu’on l’aide. » La plume est vieille et jaunie.", "Corvin a une plume blanche dans la manche. Vieille et jaunie : elle date d’avant."), dict(who="corvin", topic="L’OIE")),
        (("ask_bram", "Parler à Bram", "« Elle ? Aucune idée. » Il essuie un verre propre. « Elle n’aime pas le bruit, c’est tout. Ni les fours. L’étang, à l’est, c’est calme. Je dis ça comme ça. »", "Bram dit « elle » en parlant de l’oie. Et il m’a parlé d’un étang, comme ça."), dict(who="bram", topic="L’OIE")),
        (("pond", "Voir l’étang, à l’est", "L’oie est là, grasse et contente. À côté, une écuelle de taverne pleine de pain à la bière. Elle te siffle dessus. Elle a l’air chez elle.", "L’oie vit à l’est, nourrie au pain et à la bière, dans une écuelle de la taverne."),
         dict(where=("Un coin tranquille", "approcher sans bruit", 5, 10, [("traces/goose", 0, 0, 200), ("nature/rock_d", 1.5, .8, 0), ("nature/stump_a", -1.4, .9, 30)]), after=["ask_bram"])),
    ],
    "« Alors ? Un nom. Je note. J’ai un carnet exprès. »",
    [
        (("name_marthe", "MARTHE", "Elle avait la clé, et le four.", "« Marthe ? » Il pâlit. « C’est elle qui fait la soupe. » Il lui a parlé. Il n’a pas eu de soupe.", "J’ai accusé Marthe. Elle avait une clé et un four. Je crois maintenant qu’elle disait vrai."), dict(after=["ask_marthe"], Xp=20, Standing=-2)),
        (("name_corvin", "CORVIN", "Il avait une plume sur lui.", "« Un érudit ! Pour des plumes ! » Corvin a payé l’amende avec une phrase en langue morte que personne n’a su traduire.", "J’ai accusé Corvin, pour une plume jaunie. Il a payé sans rien dire. C’est pire."), dict(after=["ask_corvin"], Xp=20, Standing=-1)),
        (("name_bram", "BRAM", "Du pain à la bière, et une écuelle à lui.", "Bram a rendu l’oie en la portant dans ses bras. Au banquet, il n’a pas mangé. Le maire a trouvé l’oie un peu triste, en goût.", "C’était Bram. Il l’avait sauvée du four. J’ai trouvé le coupable, et l’oie a été délicieuse. Paraît-il."), dict(after=["pen", "pond"], Xp=70, Standing=2)),
        (("spare_goose", "PERSONNE", "« Elle s’est enfuie. Avec les autres, vers le sud. »", "« Une oie dodue comme ça ? Voler ? » Il regarde le ciel longtemps. « Bon courage à elle, alors. » Derrière le comptoir, un verre a cessé de grincer.", "J’ai dit que l’oie avait pris son envol. Bram ne m’a rien dit. Il m’a servi double."), dict(after=["pond"], Xp=70, Standing=1, Gets="res://Data/Items/ale.tres", GetsCount=3)),
        (("lost_goose", "AUCUNE IDÉE", "Avouer que tu ne sais pas.", "« Au moins, c’est honnête. J’écrirai : “affaire en cours”. J’en ai déjà onze. »", "Je n’ai pas trouvé. Le maire a l’habitude."), dict(Xp=10)),
    ],
    [
        ("name_marthe", "marthe", "« Tiens, des navets. Exprès pour toi. Je les ai choisis. »"),
        ("name_corvin", "corvin", "« J’écris désormais avec des plumes de corbeau. Cela attire moins les soupçons. »"),
        ("name_bram", "bram", "« Tu as fait ton travail. Moi, je lui avais donné un nom. » Il ne te dit pas lequel."),
        ("spare_goose", "bram", "« Quelqu’un t’embrasse, à l’étang. Enfin, siffle. C’est pareil. »", "« Elle a pris du poids. Je lui ai dit. Elle m’a mordu. »"),
        ("lost_goose", "firmin", "« Pour l’oie, je continue l’enquête. Je me suis interrogé de nouveau. J’ai tenu bon. »"),
    ])

# ───────────────────────────── Les lampes s'éteignent (Combegrise, E) ─────────────────────────────

inquiry(
    "lamps", "Quelqu’un souffle les lampes", 1, "combegrise", "dorn",
    "« Galerie deux, les lampes s’éteignent toutes seules. Dorn cherche qui. Moi, je cherche surtout la sortie. »",
    ("Voir Dorn pour l’affaire des lampes", "« Galerie deux. Chaque soir, on retrouve les lampes éteintes. Toutes. Mes gars parlent de fantômes, et les fantômes, ça ne prend pas de pioche. »", "LES LAMPES"),
    ("accept_lamps", "QUI ÉTAIT LÀ ?", "« Qui passe par là, le soir ? »", "« Garrun, qui compte tout. Gerda, qui vend l’huile. Ysolde, qui renifle. Et l’air, mais lui, on ne peut pas le renvoyer. »", "On éteint les lampes de la galerie deux. Dorn soupçonne Garrun, Gerda et Ysolde."),
    "Trouver qui éteint les lampes, puis le dire à Dorn", "« Tu en as vu combien ? … Retournes-y. Je ne renvoie personne sur une moitié d’histoire. »",
    [
        (("ask_garrun", "Parler à Garrun", "« Une lampe allumée pour personne, c’est de l’huile brûlée. Oui, ça m’agace. Non, je n’y descends pas : j’ai le genou. » Il a vraiment le genou.", "Garrun déteste gaspiller l’huile. Mais avec son genou, il ne descend plus depuis l’hiver."), dict(who="garrun", topic="LES LAMPES")),
        (("ask_gerda", "Parler à Gerda", "« Une lampe éteinte ne consomme rien, et moi, je vends l’huile. Réfléchis. » Tu réfléchis. Elle a raison.", "Gerda vend l’huile. Des lampes éteintes, c’est de l’argent perdu pour elle."), dict(who="gerda", topic="LES LAMPES")),
        (("ask_ysolde", "Parler à Ysolde", "« J’ai le nez. L’autre jour, j’ai dit à Dorn que ça sentait l’œuf, dans la deux. Il m’a dit de moins manger d’œufs. » Elle a de la suie sur deux doigts.", "Ysolde a de la suie sur deux doigts, ceux qui pincent une mèche. Elle avait prévenu Dorn d’une odeur."), dict(who="ysolde", topic="LES LAMPES")),
        (("shaft", "Renifler le puits d’aération", "Tu approches ta lanterne de la fente. La flamme s’allonge et devient bleue. Tu recules très poliment.", "Au puits d’aération, ma flamme est devenue bleue. Il y a du gaz dans la galerie deux. Une étincelle, et il n’y a plus de galerie."),
         dict(where=("Le puits d’aération", "approcher ta lanterne", 200, 8, [("den/den_hatch", 0, 0, 0), ("nature/rock_b", 1.7, .4, 0), ("nature/rock_d", -1.5, .9, 50)]))),
    ],
    "« J’écoute. Un nom, et il dort dehors ce soir. »",
    [
        (("name_garrun", "GARRUN", "Il compte la moindre goutte.", "Garrun est descendu se défendre. Sur un genou. Trois jours plus tard, les lampes s’éteignaient encore. Dorn te regarde autrement.", "J’ai accusé Garrun. Il a fallu quatre hommes pour le remonter. Les lampes s’éteignent toujours."), dict(after=["ask_garrun"], Xp=25, Standing=-2)),
        (("name_gerda", "GERDA", "Elle vend l’huile.", "« Elle perd de l’argent, donc c’est elle. » Dorn répète ta phrase lentement, pour voir. « Tu veux t’asseoir ? »", "J’ai accusé Gerda. Mon raisonnement tenait jusqu’à ce que je le dise à voix haute."), dict(after=["ask_gerda"], Xp=25, Standing=-1)),
        (("name_ysolde", "YSOLDE", "La suie sur ses doigts.", "« Oui, c’est moi », dit Ysolde. « Et tant que ça sentira l’œuf, je recommencerai. » Dorn l’a renvoyée. Il a rallumé les lampes lui-même.", "C’était Ysolde. Dorn l’a mise dehors et a rallumé. Le soir même, un grand bruit. Personne dedans, par chance."), dict(after=["ask_ysolde"], Xp=60, Standing=-1)),
        (("name_gas", "LE GAZ", "Montrer la flamme bleue.", "Dorn regarde ta flamme bleue. Puis les trente hommes qui mangent leur soupe. « Elle me l’avait dit. » Il s’assied. « Elle me l’avait dit. »", "Ce n’était pas qui, c’était pourquoi. Ysolde soufflait les lampes pour que personne ne saute. Dorn lui a présenté ses excuses. Devant tout le monde."), dict(after=["shaft"], Xp=110, Standing=3)),
        (("lost_lamps", "AUCUNE IDÉE", "Avouer que tu ne sais pas.", "« Des fantômes, alors. Il va falloir que je les paie. »", "Je n’ai pas trouvé. Combegrise a maintenant officiellement des fantômes."), dict(Xp=15)),
    ],
    [
        ("name_garrun", "garrun", "« Mon genou te salue. L’autre aussi, maintenant. »"),
        ("name_gerda", "gerda", "« Pour toi, l’huile est au prix fort. Comme ça, tu comprendras le commerce. »"),
        ("name_ysolde", "dorn", "« La galerie deux n’existe plus. J’ai repris Ysolde. Je n’ai pas trouvé quoi lui dire, alors je l’ai augmentée. »"),
        ("name_gas", "ysolde", "« Dorn m’écoute, maintenant. C’est épuisant. Il veut mon avis sur la soupe. »", "« Une flamme bleue. Moi, je n’avais que mon nez. On croit plus facilement une lampe. »"),
        ("lost_lamps", "ysolde", "« Des fantômes, il paraît. Ils ont de la suie sur les doigts, si tu les croises. »"),
    ])

# ───────────────────────────── Le poids juste (Combegrise, D) ─────────────────────────────

inquiry(
    "weights", "Il manque un dixième", 2, "combegrise", "garrun",
    "« Le minerai maigrit entre la mine et la fonderie. Un dixième, à chaque fois. Moi, je maigris pour moins que ça. »",
    ("Voir Garrun pour l’affaire du minerai", "« On me livre dix paniers, j’en pèse neuf. À chaque fois. Quelqu’un se sert en route. Trouve-moi un nom, et vite : j’ai promis une prime. »", "LE MINERAI"),
    ("accept_weights", "PAR OÙ PASSE-T-IL ?", "« Qui y touche, en route ? »", "« Dorn le pèse en haut, Zélie le charrie quand elle passe. Demande-leur. Inutile de regarder ma balance, elle est neuve. »", "Un dixième du minerai disparaît avant la fonderie. Dorn le pèse, Zélie le transporte. Garrun m’a dit de ne pas regarder sa balance."),
    "Trouver où passe le minerai, puis le dire à Garrun", "« C’est tout ? La prime, c’est pour un nom. Pas pour une promenade. »",
    [
        (("ask_dorn", "Parler à Dorn", "Il ouvre un carnet. « Dix paniers, pesés devant deux gars. Signé, signé. » Il tourne trois ans de pages. « Ça ne manque que depuis l’automne. »", "Le carnet de Dorn est signé par deux témoins à chaque pesée. Le minerai ne manque que depuis l’automne."), dict(who="dorn", topic="LE MINERAI")),
        (("ask_zelie", "Parler à Zélie", "« Voler des cailloux ? Je les porte déjà trop. » Elle compte sur ses doigts. « Garrun, lui, m’a commandé un poids neuf. À l’automne. Il voulait qu’il soit “un peu généreux”. »", "Zélie a vendu à Garrun un poids de balance, à l’automne. Il le voulait « un peu généreux »."), dict(who="zelie", topic="LE MINERAI")),
        (("ask_gerda", "Parler à Gerda", "« Garrun paie la mine au poids reçu. Moins il pèse, moins il paie. Je dis ça en tant que patronne. En tant que voisine, je n’ai rien dit. »", "Garrun paie les mineurs au poids qu’il trouve sur sa balance. Moins il pèse, moins il paie."), dict(who="gerda", topic="LE MINERAI")),
        (("scree", "Fouiller l’éboulis de la fonderie", "Entre deux pierres, un poids de laiton. Il est frappé « 10 » et porte la marque de la fonderie. C’est l’ancien. Quelqu’un l’a jeté loin.", "Dans l’éboulis, l’ancien poids de la fonderie. Un vrai dix. Garrun l’a remplacé par un dix qui en pèse onze."),
         dict(where=("L’éboulis", "fouiller les pierres", 120, 7, [("props/rubble", 0, 0, 0), ("traces/brass_weight", 1.25, 1.1, 20), ("nature/rock_a", -1.8, .3, 0)]))),
    ],
    "« Un nom, et la prime est à toi. Un nom qui me convienne, ce serait encore mieux. » Il pose une bourse sur la balance.",
    [
        (("name_dorn", "DORN", "Prendre la bourse. Il sourit déjà.", "Garrun compte les pièces dans ta main. Dorn a payé trois mois de « dette », sans crier. Le carnet, il l’a gardé.", "J’ai donné Dorn, et j’ai pris la bourse. Elle est lourde. Pas au point de l’oublier."), dict(Copper=160, Xp=20, Standing=-4)),
        (("name_zelie", "ZÉLIE", "Elle n’est pas d’ici : ça arrange tout le monde.", "« La colporteuse ! Je le savais. » Il ne savait rien, mais il paie. Zélie a haussé les épaules et ses prix.", "J’ai donné Zélie. Elle n’a même pas eu l’air surprise. C’est ça qui m’ennuie."), dict(after=["ask_zelie"], Copper=120, Xp=20, Standing=-2)),
        (("name_client", "TOI", "« Dix paniers, un poids de onze. »", "Le poids tombe sur la balance. Le plateau descend un peu trop. Garrun ne dit rien. Derrière toi, les mineurs non plus, et ils sont nombreux.", "C’était mon client. Il a remboursé, panier par panier. La prime, évidemment, je l’attends encore."), dict(after=["scree", "ask_zelie"], Xp=190, Standing=4)),
        (("quiet_weight", "ENTRE NOUS", "Lui rendre son vrai poids, sans témoin.", "Il le reconnaît. Il devient très rouge, puis très vieux. « Le toit fuyait. » Le lendemain, dix paniers pèsent dix paniers.", "J’ai rendu le vrai poids à Garrun, sans témoin. Le minerai a cessé de maigrir. Personne n’a su pourquoi."), dict(after=["scree"], Xp=140, Gets="res://Data/Items/iron_ingot.tres", GetsCount=4, Standing=1)),
        (("lost_weights", "AUCUNE IDÉE", "Avouer que tu ne sais pas.", "Il a l’air soulagé. C’est rare, chez un client déçu.", "Je n’ai pas trouvé. Garrun m’a remercié avec beaucoup trop de chaleur."), dict(Xp=20)),
    ],
    [
        ("name_dorn", "dorn", "« Trois mois, je paie. Et j’écris tout. Un jour, quelqu’un saura lire. »"),
        ("name_zelie", "zelie", "« Pour toi ? Le double. C’est un prix juste : je l’ai pesé chez Garrun. »"),
        ("name_client", "dorn", "« Dix paniers, dix paniers. J’ai encadré la page. »", "« Tu as laissé une bourse sur la table pour nous. Ici, tu ne paieras pas ta soupe. Sauf à Gerda. Gerda s’en fiche. »"),
        ("quiet_weight", "garrun", "« Le toit ne fuit plus. J’ai vendu la belle balance. L’ancienne suffit. »"),
        ("lost_weights", "garrun", "« Toujours un dixième qui manque. Un vrai mystère ! » Il rit trop fort."),
    ])

# ───────────────────────────── La page arrachée (Hautegarde, D) ─────────────────────────────

inquiry(
    "torn_page", "Registre dix-neuf, page arrachée", 2, "hautegarde", "roswitha",
    "« On a volé une page à la guilde. Une page ! Il y a des gens qui ont vraiment tout. »",
    ("Voir la capitaine Roswitha, à Hautegarde", "« Le registre des absents. Ceux qui ne sont pas rentrés. Demain, on barre les noms de trois ans. Et cette nuit, on a arraché la page. Trouve-la. »", "LA PAGE"),
    ("accept_page", "QUI ÉTAIT AU HALL ?", "« Qui est passé, hier soir ? »", "« Isidore, qui emballe ses pommes dans n’importe quoi. Mélisande, qui chante les morts. Radegonde, qui rapportait les nappes. »", "On a volé la page des absents, la veille du jour où l’on barre leurs noms. Au hall : Isidore, Mélisande, Radegonde."),
    "Retrouver la page, puis en parler à Roswitha", "« Trois personnes au hall, et tu reviens déjà ? Continue. »",
    [
        (("ask_isidore", "Parler à Isidore", "Il déballe une pomme pour te montrer le papier. « Une affiche de foire. Je ne prends que les affiches : l’encre des registres donne un goût. » Il a donc essayé.", "Isidore emballe ses pommes dans des affiches. L’encre des registres donne un goût. Il en a l’air sûr."), dict(who="isidore", topic="LA PAGE")),
        (("ask_radegonde", "Parler à Radegonde", "Elle plie un drap sans te regarder. « Je rapportais les nappes, oui. » Un temps. « Tu sais ce qu’ils font, quand ils barrent ? Ils rendent le lit. »", "Radegonde rapportait les nappes. Elle sait très bien ce qu’il arrive quand on barre un nom : on rend le lit à un autre."), dict(who="radegonde", topic="LA PAGE")),
        (("ask_mathurin", "Parler à Mathurin", "« La nuit, je compte les fenêtres. Au lavoir du bas, il y a une bougie depuis trois ans, toujours la même heure. Hier, il y en avait une autre, au bord de l’eau, dehors. »", "Une bougie brûle chaque nuit au lavoir depuis trois ans. Hier, il y en avait une au bord de l’eau, hors des murs."), dict(who="mathurin", topic="LA PAGE")),
        (("ask_ludmilla", "Parler à Ludmilla", "« Rien vu à la porte. Enfin, si : Radegonde, avec un panier, à l’aube. Elle a dit “le linge”. Il n’y avait pas de linge. Je n’ai pas insisté. Elle pleurait. »", "Radegonde est sortie à l’aube avec un panier sans linge. Elle pleurait."), dict(who="ludmilla", topic="LA PAGE")),
        (("wash_stone", "Chercher la bougie, hors des murs", "Sous une pierre à laver, la page, pliée en huit. Onze noms. Un seul est souligné : « Renaud, fils de Radegonde, parti au printemps ». À côté : « il a pris son manteau ».", "J’ai trouvé la page. Renaud, le fils de Radegonde, y est inscrit. Demain, on devait le barrer. Elle a écrit : « il a pris son manteau »."),
         dict(where=("La pierre à laver", "soulever la pierre", 150, 15, [("nature/rock_c", 0, 0, 0), ("props/crate", 1.6, .6, 25), ("gather/flat_stones", -1.3, .9, 0)]), after=["ask_mathurin", "ask_ludmilla"])),
    ],
    "« Alors, cette page ? Demain à l’aube, on barre. C’est la règle : trois ans. »",
    [
        (("name_isidore", "ISIDORE", "Il emballe avec du papier.", "On a déballé soixante pommes devant tout le marché. Soixante affiches de foire. La page n’y était pas. Les pommes ne se sont pas vendues.", "J’ai accusé Isidore. Soixante pommes déballées, et aucune page. Il les a toutes remballées, une par une."), dict(after=["ask_isidore"], Xp=30, Standing=-2)),
        (("name_radegonde", "RADEGONDE", "Lui rendre la page, et dire qui l’a prise.", "Roswitha lit la page, puis le nom souligné. Elle barre quand même : c’est la règle. Le lendemain, il n’y a pas eu de bougie au lavoir.", "C’était Radegonde. La règle est la règle : on a barré Renaud. La bougie du lavoir s’est éteinte."), dict(after=["ask_ludmilla", "wash_stone"], Xp=120, Standing=1)),
        (("wet_page", "« ILLISIBLE »", "Rendre une page trempée dans la rivière.", "Roswitha regarde l’encre couler sur son bureau. « Illisible. Donc, on ne peut rien barrer. » Elle la range avec beaucoup de soin. « C’est la règle. »", "J’ai trempé la page avant de la rendre. On ne barre pas ce qu’on ne peut pas lire. Je crois que Roswitha a compris avant moi."), dict(after=["wash_stone"], Xp=150, Standing=3)),
        (("lost_page", "AUCUNE IDÉE", "Avouer que tu ne sais pas.", "« Bien. On les barrera de mémoire. » Elle s’arrête. « Non. En fait, non. »", "Je n’ai pas trouvé la page. Elle doit être bien là où elle est."), dict(Xp=20)),
    ],
    [
        ("name_isidore", "isidore", "« Une pomme ? Je te la donne déballée. Pour que tu voies bien. »"),
        ("name_radegonde", "radegonde", "« On a rendu le lit. À un petit jeune, très poli. Il a laissé son manteau à la patère. À la même. »"),
        ("wet_page", "radegonde", "« Il paraît que l’encre a coulé. Je connais ça, les taches. » Elle te tend un linge plié. Il est encore chaud.", "« La bougie ? Oh, c’est l’habitude. Et s’il rentre tard. »"),
        ("lost_page", "roswitha", "« Page dix-neuf : manquante. J’ai demandé qu’on arrête de chercher. »"),
    ])

# ───────────────────────────── Des pas au grenier (Hautegarde, C) ─────────────────────────────

inquiry(
    "attic", "Des pas au-dessus de Léopold", 3, "hautegarde", "leopold",
    "« Léopold entend marcher dans son grenier. Avec deux gardes chez lui ! Ou justement : avec deux gardes chez lui. »",
    ("Voir Léopold, au quartier haut", "« On marche au-dessus de moi. La nuit. Des petits pas. Il me manque du fromage, une couverture et un chandelier. J’exige un coupable de bonne famille. »", "LE GRENIER"),
    ("accept_attic", "QUI LOGE ICI ?", "« Qui vit chez toi ? »", "« Deux gardes, qu’on m’impose : Evrard et Ludmilla. Ils mangent. Et Ségolène a refait mon toit, elle a donc vu mon grenier. »", "Léopold entend des pas au grenier. Il lui manque du fromage et une couverture. Il soupçonne Evrard, Ludmilla et Ségolène."),
    "Trouver qui marche au grenier, puis le dire à Léopold", "« C’est maigre. J’avais demandé une enquête, pas une visite. »",
    [
        (("ask_evrard", "Parler à Evrard", "« Du fromage ? Je ne supporte pas le lait. Ça s’entend, la nuit, si j’en mange. » Il baisse la voix. « Les pas, là-haut, je les entends aussi. Ils sautent la marche qui grince. »", "Evrard ne supporte pas le lait. Et celui du grenier connaît la marche qui grince : ce n’est pas sa première nuit."), dict(who="evrard", topic="LE GRENIER")),
        (("ask_segolene", "Parler à Ségolène", "« J’ai laissé une lucarne ouverte, pour que le bois respire. Elle est minuscule. Il faudrait être un chat, ou avoir douze ans. »", "Ségolène a laissé une lucarne ouverte. Un adulte n’y passe pas."), dict(who="segolene", topic="LE GRENIER")),
        (("ask_garance", "Parler à Garance", "« Moi ? Je dors chez moi ! » Elle a une miette de fromage au col et un pli de couverture sur la joue. « Maman travaille la nuit. Chez moi, la nuit, c’est très grand. »", "Garance a une miette de fromage au col. Sa mère travaille la nuit. Elle dit que chez elle, la nuit, c’est très grand."), dict(who="garance", topic="LE GRENIER")),
        (("backyard", "Fouiller derrière les remparts", "Un chandelier d’argent, soigneusement caché. Autour, des bouts de bougie et un livre d’images. Il n’a jamais été à vendre : il servait à lire.", "Le chandelier est caché dehors avec un livre d’images. Personne ne voulait le vendre. Quelqu’un lisait."),
         dict(where=("Une cachette", "regarder derrière la caisse", 60, 14, [("props/crate", 0, 0, 15), ("props/crate", .9, .5, 60), ("props/sack", -1.0, .6, 0), ("nature/rock_d", 1.9, 1.3, 0)]))),
    ],
    "« Eh bien ? J’ai fait préparer une cave. Elle est très propre. »",
    [
        (("name_evrard", "EVRARD", "Il loge juste dessous.", "Evrard dort à la caserne, maintenant. Léopold est ravi : une chambre de gagnée. Les pas, eux, continuent.", "J’ai accusé Evrard. Il a refait son paquetage sans un mot. Le soir même, on marchait encore au grenier."), dict(after=["ask_evrard"], Xp=40, Standing=-2)),
        (("name_garance", "GARANCE", "La miette, la lucarne, le livre.", "Il la fait descendre. Elle rend la couverture, pliée. « Pardon, monsieur. » Il referme la lucarne lui-même. Il a mis longtemps à trouver le loquet.", "C’était Garance. Elle a rendu la couverture. Léopold dort au calme, maintenant. Il dit que c’est très calme."), dict(after=["ask_garance", "backyard"], Xp=170, Standing=0)),
        (("rats", "DES RATS", "« De gros rats. Qui lisent. »", "« Des rats. » Il regarde l’assiette de fromage qu’il vient de poser au pied de l’échelle. « Bien sûr. Alors il faudra leur en remettre demain. »", "J’ai dit que c’étaient des rats. Léopold leur laisse du fromage. Et depuis hier, une bougie."), dict(after=["ask_garance", "backyard"], Xp=220, Standing=2)),
        (("lost_attic", "AUCUNE IDÉE", "Avouer que tu ne sais pas.", "« Des revenants. Dans MON quartier. » Il a l’air un peu flatté.", "Je n’ai pas trouvé. Léopold raconte partout que sa maison est hantée. On l’invite davantage."), dict(Xp=30)),
    ],
    [
        ("name_evrard", "evrard", "« La caserne, ça va. On est quarante. Quelqu’un mange du fromage. »"),
        ("name_garance", "leopold", "« Plus un bruit. C’est ce que j’avais demandé. » Il regarde le plafond. « C’est ce que j’avais demandé. »"),
        ("rats", "garance", "« Les rats de Léopold ont eu des biscuits. Je le sais, je connais bien les rats. »"),
        ("rats", "leopold", "« Les rats ont fini le livre d’images. J’en ai acheté un autre. Pour les rats. »"),
        ("lost_attic", "leopold", "« Mon revenant a rapporté la couverture. Lavée. Je suis hanté par quelqu’un de bien. »"),
    ])

# ───────────────────────────── Le premier chapitre ─────────────────────────────


def chapter():
    f = File()
    slip = lambda id, goal, place, prompt, said, note, next, **more: step(
        f, id, goal, said, [choice(f, id + "_keep", "GARDER LE TALON", "Un bout de papier de plus.", more.pop("reply"), note, next, Xp=more.pop("xp"))], dungeon=place, prompt=prompt, **more)
    steps = [
        step(f, "errand", "Demander à Garin ce qu’est ce vieux paquet",
             "« Pour tes six ans, on t’avait commandé une épée. Une petite. Elle n’est jamais arrivée. » Son épaule grince. « Le livreur dormait au Vieux-Moulin. Je n’ai jamais demandé. »",
             [choice(f, "promise", "JE LA RAMÈNE", "« Je passe devant, de toute façon. »", "« Elle sera trop petite. » Un temps. « Ramène-la quand même. »", "Mon père avait commandé une épée pour mes six ans. Elle n’est jamais arrivée. Le livreur dormait au Vieux-Moulin.", "mill"),
              choice(f, "why_now", "POURQUOI MAINTENANT ?", "« Tu n’en avais jamais parlé. »", "« Ta mère y pense encore. Moi, non. » Il y pense.", "Mon père m’a parlé d’une épée commandée pour mes six ans, jamais arrivée. Il n’y pense plus. Il connaît encore la date de la commande.", "mill")],
             who="garin", topic="LE VIEUX PAQUET"),
        slip("mill", "Chercher la trace du paquet dans les Caves du Vieux-Moulin", "vieux_moulin", "lire le talon de livraison",
             "« Une petite épée, pour la Croisée. Adresse juste. Prénom illisible. Retour par la Carrière. »",
             "Le paquet est bien arrivé au moulin, tout près de chez nous. On l’a renvoyé : l’adresse était juste, le prénom illisible.", "quarry",
             reply="Il était là. À une heure de marche de chez toi. On l’a renvoyé pour un prénom.", xp=60),
        slip("quarry", "Suivre le paquet jusqu’à la Carrière éteinte", "carriere", "lire le talon de la carrière",
             "« Vu passer. L’encre a coulé, juste à l’endroit du prénom. Le reste est sec. Retour par le Puits des Fileuses. »",
             "À la Carrière, même histoire. L’encre a coulé à l’endroit du prénom, et nulle part ailleurs.", "well",
             reply="Tu passes le doigt dessus. Le papier est lisse. Comme si l’on n’avait rien écrit.", xp=140),
        slip("well", "Suivre le paquet jusqu’au Puits des Fileuses", "puits_fileuses", "lire le talon du puits",
             "« J’ai recopié l’étiquette, elle était abîmée. Prénom compris. Je l’ai relue trois fois. » Sous la phrase, une étiquette neuve. À la place du prénom, rien.",
             "Au Puits, quelqu’un a recopié l’étiquette, prénom compris. Le prénom n’y est plus.", "garrison",
             reply="Une étiquette toute neuve, avec un trou au milieu de la phrase.", xp=260),
        step(f, "garrison", "Suivre le paquet jusqu’à la Garnison oubliée",
             "« Colis suspect. Une épée d’enfant. J’ai écrit le prénom hier soir au registre. Ce matin, la ligne est vide. Je n’ai pas bu. » La place est toujours vide.",
             [choice(f, "write_name", "ÉCRIRE TON PRÉNOM", "La place est libre. C’est ton paquet, après tout.", "L’encre prend tout de suite. Ton prénom tient dans la place à la lettre près. Comme s’il n’avait jamais été ailleurs.", "À la Garnison, j’ai écrit mon prénom dans le blanc. Il y tient à la lettre près. L’encre n’a pas bougé, cette fois.", "depot", Xp=420),
              choice(f, "leave_blank", "LAISSER LE BLANC", "Quelqu’un tenait à cette place.", "Tu refermes le registre. Derrière toi, tu jurerais que la plume a roulé.", "À la Garnison, le prénom écrit le soir avait disparu le matin. J’ai laissé la ligne vide. Elle n’est peut-être pas à moi.", "depot", Xp=420)],
             dungeon="garnison", prompt="lire le registre des colis"),
        step(f, "depot", "Descendre au dépôt de la Garnison, un étage plus bas",
             "Le paquet est là, rangé tout seul. « Motif : ne concerne personne. » Le bon de commande est de la main de ton père : la date, le prix, « pour la main gauche ». Le prénom a été gratté.",
             [choice(f, "take_blade", "PRENDRE L’ÉPÉE", "C’est pour ça que tu es là.", "Elle est légère. La garde tourne du mauvais côté. Dans ta main droite, elle tire un peu, comme une main qu’on te reprend.", "J’ai retrouvé l’épée de mes six ans. Elle est faite pour la main gauche. Je me sers de la droite.", "home", Xp=700)],
             dungeon="garnison", floor=1, prompt="ouvrir le paquet"),
        step(f, "home", "Rapporter l’épée à ta mère",
             "Elle la pose sur sa paume. « Pour la main gauche, oui. Tu faisais tout de la gauche. » Elle regarde ta main droite. « Avant la fièvre. »",
             [choice(f, "say_it", "LE DIRE", "« Je ne me souviens d’aucun avant. »", "Elle ne pleure pas. Elle prend ta main droite, et la garde. « Alors il y a un petit garçon que personne n’a cherché. » Puis : « Ne t’arrête pas de rentrer pour ça. »", "Je le lui ai dit. Elle a gardé ma main longtemps. Nous sommes deux à le chercher, maintenant.", GetsWeapon="res://Data/Weapons/six_years_sword.tres", Xp=900),
              choice(f, "lie_home", "« J’AI CHANGÉ DE MAIN »", "Un mensonge, pour ce soir.", "« Bien sûr. » Elle range le bon de commande avec tes habits de cinq ans. Elle laisse le coffre ouvert. « Garde l’épée. Elle t’attendait. »", "J’ai dit que j’avais changé de main. Elle m’a cru. Elle a laissé le coffre ouvert toute la nuit.", GetsWeapon="res://Data/Weapons/six_years_sword.tres", Xp=900),
              choice(f, "ask_name", "LE PRÉNOM", "« Dans le blanc, mon prénom tenait. »", "« Évidemment, c’est le tien. » La cuillère s’arrête. « Pourquoi dis-tu “tenait” ? » Aucun de vous deux n’a fini sa soupe.", "Je lui ai parlé du prénom. Elle a compris avant moi : si l’encre me l’a pris, c’est qu’elle l’avait pris à quelqu’un.", after=["write_name"], GetsWeapon="res://Data/Weapons/six_years_sword.tres", Xp=900)],
             who="ysane", topic="L’ÉPÉE"),
    ]
    echoes = [
        echo(f, "say_it", "ysane", "« J’ai remis deux cuillères. Une de chaque côté. On ne sait jamais. »", "« Mange. On cherche mieux le ventre plein. Ça vaut pour vous deux. »"),
        echo(f, "say_it", "garin", "« Ta mère m’a dit. » Il regarde la route. « Je n’ai rien vu. Un garde. Sous mon toit. » Puis : « Tu es de la maison. Ça, je l’ai vu. »"),
        echo(f, "lie_home", "ysane", "« Tu tiens ta cuillère de la droite. Je regarde, c’est tout. Une mère, ça regarde. »"),
        echo(f, "lie_home", "garin", "« Belle lame. Trop petite. » Il la tient de la main gauche, un instant. « Bien équilibrée. »"),
        echo(f, "ask_name", "ysane", "« J’ai cousu ce prénom sur tout. J’ai vérifié. Il est partout. Je ne sais plus à qui je l’ai cousu. »"),
        echo(f, "ask_name", "garin", "« Un prénom, ça se partage. Le pain aussi. » C’est la phrase la plus longue de sa semaine."),
    ]
    tale(f, "parcel", "Le paquet de tes six ans", 0, "croisee",
         ["« Ton père attend un paquet depuis onze ans. Il dit que non. Il regarde la route tous les matins. »"], steps, echoes,
         IsChapter="true", Ending=f.link("res://Data/Story/chapter_one.tres"))


def ending():
    """Les planches de fin : les dessins de l'introduction, relus autrement."""
    f = File()
    amber, blue = "Color(0.95, 0.66, 0.28, 1)", "Color(0.35, 0.68, 1, 1)"
    pages = [
        [("3_swords", amber, "Mon père m’a appris à tenir une épée. De la main droite.")],
        [("3_fever", amber, "Mais dans ce lit, avant la fièvre, un petit garçon faisait tout de la gauche.")],
        [("4_mirror", blue, "Ce soir, dans le miroir, mon reflet tient la petite épée de la main gauche. Il la tient mieux que moi.")],
        [(None, blue, "Quelqu’un vivait ici avant moi. Il avait cinq ans. Je vais le retrouver.")],
    ]
    made = []
    for page in pages:
        panels = [f.part("StoryPanelResource", Image=image and f.link(f"res://Assets/Story/{image}.png"), Text=text(said), Accent=accent) for image, accent, said in page]
        made.append(f.part("StoryPageResource", Panels=f.many("StoryPanelResource", panels)))
    f.save("Data/Story/chapter_one.tres", "StoryResource", Pages=f.many("StoryPageResource", made))


chapter()
ending()

# ───────────────────────────── Les annonces au tableau ─────────────────────────────

for id, tale_id, title, said, author, hand, rank, gold, xp, points, advice, thanks in [
    ("inquiry_goose", "goose", "Disparition d’une oie", "Mon oie de banquet a disparu. Porte fermée, quatre clés, aucun aveu. Je paie pour un nom. Discrétion exigée.", "Firmin Courtepaille, maire", 1, 0, 45, 60, 20,
     "Une enquête, ça se marche. Interrogez dans l’ordre qui vous plaît, puis retournez voir le maire. Vous avez le droit de vous tromper. Eux s’en souviendront.", "Affaire classée. J’ai fait graver une plaque. Il n’y a pas de quoi, mais le graveur avait besoin de travail."),
    ("inquiry_lamps", "lamps", "Lampes soufflées, galerie deux", "On éteint mes lampes. Tous les soirs, toute la galerie. Je veux savoir qui, avant que mes gars ne veuillent plus descendre.", "Dorn, chef de galerie", 0, 1, 90, 150, 32,
     "Demandez-vous qui, mais aussi pourquoi. Dans une mine, le pourquoi a souvent meilleure odeur que le qui. Ou pire.", "C’est réglé. J’ai fait écrire sur la porte : « Si ça sent l’œuf, on remonte. » On rit, mais on remonte."),
    ("inquiry_weights", "weights", "Un dixième en moins", "Du minerai disparaît en route. Prime pour un nom. N’importe lequel fera l’affaire, pourvu qu’il soit vite trouvé.", "Garrun, maître fondeur", 0, 2, 150, 320, 45,
     "Il paie beaucoup pour une petite affaire. Je dis ça comme ça. Regardez aussi ce qu’on vous demande de ne pas regarder.", "Payé. C’est la guilde qui a insisté. Longuement."),
    ("inquiry_page", "torn_page", "Une page du registre dix-neuf", "On a arraché une page à un registre de la guilde. Papier sans valeur. Nous la voulons quand même, avant demain.", "Capitaine Roswitha, garde de Hautegarde", 0, 2, 190, 420, 50,
     "La page des absents. Aurore n’en dort plus. Parlez à ceux qui veillent la nuit : ils voient les autres veiller.", "Dossier refermé. J’ai demandé à la guilde de compter quatre ans, désormais. Personne n’a discuté."),
    ("inquiry_attic", "attic", "Présence au grenier", "Des pas, la nuit, au-dessus de ma tête. Du fromage manque. J’ai du monde chez moi, et je les trouve tous louches.", "Léopold, quartier haut", 2, 3, 380, 900, 90,
     "Un voleur prend ce qui se vend. Regardez ce qui manque : le fromage, la couverture. Ça ne se vend pas.", "La guilde a son argent, moi, mon silence. Dites… passez quand vous voulez. Le grenier est grand."),
]:
    f = File()
    f.save(f"Data/Quests/{id}.tres", "QuestResource", Id=text(id), Title=text(title), Description=text(said), Author=text(author), Hand=hand, Kind=6, Tale=f.link(f"res://Data/Story/{tale_id}.tres"),
           Count=1, MinRank=rank, RewardGold=gold, RewardXp=xp, RankPoints=points, Once="true", Advice=text(advice), Thanks=text(thanks))
print("histoires écrites")
