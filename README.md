# Isekai (nom de code)

RPG tactique au tour par tour, en 3D low poly, sur grille hexagonale. Progression lente et
sans classe, combat à base de deck de cartes, monde persistant, jouable seul ou à deux (Steam).

La conception complète est dans `Docs/` (copie des documents du projet Claude « Futur Jeu ») :
`notes-de-conception.md`, `plan-de-production.md`, `regles-techniques.md`.

## Prérequis

- **Godot 4.7.2, édition .NET** (godotengine.org — pas l'édition standard ni la version Steam de Godot).
- **SDK .NET 8** ou plus récent (`dotnet --list-sdks` pour vérifier).
- **Git**.
- **Steam** lancé et connecté, pour tester les fonctions Steam (sinon le jeu démarre en mode hors ligne).

## Ouvrir et lancer

Raccourcis (double-clic) dans `Tools/` : `ouvrir-editeur.bat`, `lancer-jeu.bat`, `verifier.bat`
(compilation + tests + lancement de contrôle), `version-jouable.bat` (copie à part dans `..\Isekai-jouable`,
pour jouer sans l'éditeur, au dernier commit). Le chemin de Godot se règle dans `Tools/godot-path.bat`.

Ou à la main :


1. Ouvrir Godot, **Importer** le dossier du projet (`project.godot`).
2. Compiler une première fois : bouton **Build** (marteau) en haut à droite de l'éditeur.
3. Lancer avec **F5**. Le jeu démarre sur le menu principal ; « Explorer » ouvre le bac à sable
   hexagonal (ZQSD pour marcher, clic pour aller quelque part ou attaquer un monstre, Maj pour
   sprinter, Ctrl pour s'accroupir, E maintenu pour attaquer ou récolter, clic droit (molette enfoncée en combat) pour tourner la vue, molette pour zoomer, Échap pour revenir).

### Options de lancement (développement)

À passer après `--` sur la ligne de commande de Godot, ou dans
*Débogage → Personnaliser les arguments de lancement* :

| Option | Effet |
|---|---|
| `--start=Exploration` | Démarre directement dans l'état indiqué (sans passer par le menu) |
| `--start=Prologue` / `--start=HeroCreation` | Démarre à l'introduction dessinée, ou à la création du personnage |
| `--rush` | Développement (avec `--start=Prologue`) : enchaîne introduction, création et monde sans attendre |
| `--story-page=2` | Développement : montre cette planche de l'introduction, toutes cases posées |
| `--look=12` / `--face` | Développement : impose une apparence tirée au sort ; ouvre la création sur le visage |
| `--offline` | Force le mode hors ligne (sans Steam) |
| `--screenshot=Captures/x.png` | Enregistre une capture de la fenêtre après 3 s, puis quitte (dossier `Captures/`, ignoré par Git) |
| `--screenshot-delay=8` | Délai avant la capture, en secondes |
| `--autoplay` | Développement : le héros est joué par l'IA en combat (test de combats complets) |
| `--camp` | Développement : ouvre le feu de camp dès l'arrivée en exploration |
| `--deck` | Développement : ouvre l'écran Deck (consultation) dès l'arrivée |
| `--no-prep` | Développement : saute la préparation des combats (captures de la main) |
| `--place=lieu` | Développement : impose le terrain des combats (`Plain`, `Forest`, `Rocks`, `Hill`, `Shore`, `Road`, `Ruins`, `Cave`, `Vault`) |
| `--demo-ground` | Développement : feu, glace et toiles autour des ennemis au premier tour, pour contrôler leur dessin |
| `--fight-deck` | Développement (avec `--fight`) : ouvre le deck dès le premier tour ; `--combos` (avec `--deck`) montre les enchaînements |
| `--demo-plan` | Développement : compose un tour type en combat (s'approcher, frapper) pour vérifier la file et le fantôme ; `--demo-plan=play` le valide aussi à chaque tour |
| `--card-xp=50` | Développement : donne cette XP à chaque carte (tester niveaux et évolutions) |
| `--stamina=25` | Développement : fixe l'endurance du héros (tester les paliers de fatigue) |
| `--drop-chance=1` | Développement : chance de butin des cartes de compétence rares (1 = toujours) |
| `--hold=move_back` | Développement : maintient une touche d'action (tester le déplacement au clavier) |
| `--save-slot=essai` | Développement : sauvegarde et reprise dans un emplacement de test (sans toucher la vraie partie) |
| `--give-loot` | Développement : un exemplaire de chaque objet de butin dans le sac |
| `--at-village` / `--village=1 --who=corvin` | Développement : démarre au village, devant ce service (0 guilde, 1 marchand, 2 auberge, 4 entraînement, 5 atelier) rendu par cette personne ; `--show=master` et `--show=stall` : un maître, un étal (bâché la nuit) |
| `--gold=200` | Développement : fixe la bourse du héros |
| `--bag` | Développement : ouvre le sac dès l'arrivée |
| `--equip=hunting_bow,round_shield` | Développement : donne et équipe ces armes |
| `--worn=0.8` | Développement : l'équipement a déjà perdu cette part de sa solidité (avec `--show=repair` : chez le fondeur) |
| `--demo-aim` / `--demo-stance=Ready_Heavy` | Développement : la flèche de visée posée sur l'ennemi le plus proche ; la posture d'attente du héros |
| `--helped` / `--left=worn_sword` | Développement : le combat d'un groupe d'aventuriers, avec son chef ; cette arme dans la main gauche (avec `--skills=main_leste,elan,ambidextre`) |
| `--show=heap` / `heap:shut` | Développement : un butin à ramasser, ouvert ou encore par terre |
| `--demo-swap` | Développement : le tour type de `--demo-plan` sort aussi l'arme du dos |
| `--level=13` / `--skills=premier_sang,oeil_vif` | Développement : niveau du héros, compétences apprises (l'arbre s'ouvre avec `--press=T`) |
| `--goal=Waves` / `--with=goblin_archer` | Développement (avec `--near=… --fight`) : impose un but au combat (`Waves`, `Thief`, `Hold`, `Protect`, `Ritual`), ajoute des ennemis |
| `--show=leap:0.34` / `gatemenu:0` | Développement : le bond dans le dos, figé à cette seconde du saut ; la porte d'un donjon et sa règle du butin |
| `--show=practice` / `waves` / `swap` | Développement : le terrain d'essai de Hilda, la série de vagues, la leçon des deux armes |
| `--show=strides` / `strides:wolf` | Développement : le même corps à sept vitesses, figé de profil, pour juger le mélange des allures (contrôle chiffré : `--probe=strides`) |
| `--show=fugitive` / `--show=stage --bag` | Développement : un bandit revenu avec une arme volée ; une arme de fortune prête à être améliorée |
| `--show=trail:Stash` / `melee:menu` / `plea --plea` | Développement : une piste (`Smoke`, `Trouble`, `:end:look` au bout), une bagarre (`melee:all`, `melee:help`), un gobelin qui se rend ; `--trades` : une case de métier à chaque combat ; `--balance=melee1` à `4` |
| `--rares` / `--equip=stalker_hat` | Développement : les huit pièces rares dans le sac ; `--equip=` met aussi les pièces de tenue |
| `--show=cache:0` / `wounded:0` / `rest:1` / `crawl:0` / `farcrawl:0` / `fork:2` / `corner:1` / `side:2` | Développement : devant un passage de côté ou dans la seconde route du donjon n° 0 à 3 |
| `--play-journal` | Développement : tient le journal de partie même pendant une vérification ou une capture (il est dans `user://journal`) |
| `--balance=rare` | Développement : ce que chaque pièce rare change aux chances de gagner |
| `--show=hatch` / `hatch:menu` / `floor:Dark` / `floor:Crowd:guard` | Développement : l'expédition sous le Vieux-Moulin : la trappe, le choix, un étage (`Crowd`, `Dark`, `Water` ; `:end:menu` au fond), le coffre d'un gardien (`:climb` : remonté) |
| `--show=versions` / `--show=dungeonmaster:0` | Développement : le choix entre deux versions d'une carte ; le combat contre le maître d'un donjon (0 à 5), arrêté sur son grand coup avec `--hold-blow` |
| `--bestiary` | Développement : ouvre la collection (`=full` : tout le bestiaire ; `=fish`, `=finds` : ces pages, à demi remplies) |
| `--show=coach` / `--show=trace:old_root` | Développement : l'arrêt de la carriole (`coach_menu` : le choix du trajet) ; une trace de grande bête (`amber_queen`, `thunderhorn`) |
| `--balance=cards1` / `greats` / `money` | Développement : ce que vaut chaque carte (`cards1` à `cards4`), les grandes bêtes rares, ce que laisse chaque monstre |
| `--show=fish` / `fish:bite` / `fish:fight` | Développement : au bord de l'eau, une ligne lancée, à l'instant voulu |
| `--town=essarts --show=ruins_3` | Développement : un village à relever, trois lieux rebâtis (0 à 9 ; `_notice` les demandes, `_menu` le papier d'un lieu, `_forge`, `_well`… devant ce lieu) |
| `--show=yard` | Développement (avec `--at-village`) : un chantier à financer |
| `--town=combegrise` | Développement : avec `--show=works_…` ou `--show=feast`, dans un autre village (`_bell`, `_winch`, `_bath`, `_glass`) |
| `--flooded` | Développement : avec `--show=dungeonfight:5`, l'eau de la citerne déjà montée |
| `--first-day=swap` (`:done`, `:talk`) | Développement : un pas des premiers jours, à faire, déjà fait ou en train d'être raconté |
| `--near=alpha_wolf` | Développement : place le héros à 3 cases du repaire de ce monstre |
| `--fight` | Développement (avec `--near`) : engage aussitôt le combat contre ce monstre |
| `--escort` | Développement : un groupe d'aventuriers escorte le héros |
| `--goto=40,10` | Développement : place le héros sur cette dalle (monde en chunks) |
| `--host` | Partie à deux : héberge (port UDP 24680) |
| `--join=127.0.0.1` | Partie à deux : rejoint l'hôte à cette adresse (`adresse:port` possible) |
| `--probe=duo` | Développement : contrôle de la partie à deux ; un jeu avec `--demo-friends`, un autre avec `--demo-friends --visit=demo1` |
| `--probe=steam` | Développement : contrôle du module Steam avec le vrai Steam (lancé et connecté) ; n'envoie rien à personne |
| `--film=200,180,30,17,24,12,3` | Tournage (avec `--write-movie x.avi --fixed-fps 30` de Godot) : la caméra tourne autour du héros sans interface (lacet, recul et plongée, du début à la fin, puis hauteur) ; `--film-from=3 --film-for=5` : quand ; `--film-empty` : sans le héros ; `--film-duel` : cadre de profil le héros et son adversaire ; `--film-hud` : garde l'interface ; `--film-words` : garde les chiffres au-dessus des têtes ; `--film-behind` : lacet compté depuis la caméra du jeu ; `--film=still` : cadrage du jeu sans interface ; `--film=hud` : vue du jeu ; `--film=title` : carte de titre |
| `--demo-friends` | Développement : des amis inventés à la place de Steam, tous joignables sur cet ordinateur |
| `--visit=<joueur>` | Rejoint ce joueur (c'est l'option que Steam donne au jeu quand on accepte une invitation) |
| `--show=duofight` | Développement : avec `--host` et `--join=…`, un combat à deux joué à la main (`--demo-plan` compose les tours) |
| `--coop` | Développement : ouvre « Rejoindre un ami » dans le menu principal |
| `--pause` | Développement : ouvre le menu de pause dès l'arrivée en exploration (`--pause=options` : options ; `--pause=friends` : inviter un ami ; `--pause=ask` : invitation reçue en pleine partie) |
| `--studio=C:/photos[,wolf@0.3@26]` | Développement : photographie les personnages et les gestes du jeu pour les portraits et les cartes (nom, moment, tour), puis se ferme ; ensuite `Tools/blender/illustrer_photos.py` |
| `--parade=goblin_raider,yeti --perform` | Développement : ces monstres marchent, courent, jouent tous leurs gestes, encaissent et tombent, devant la caméra |
| `--react=perfect` | Développement : réagit seul en combat (`perfect`, `parry`, `dodge`, `slip` pour une esquive ratée, ou `miss`), même avec `--autoplay`, pour vérifier la parade et les QTE d'enchaînement |
| `--gaze=-15,40` | Développement : inclinaison (négatif : vers le ciel) et orientation du regard, en degrés |
| `--hour=22` | Développement : fige l'heure du monde (nuit, aube…) |
| `--hamlet` | Développement : démarre dans le hameau (`--hamlet=x,z,lacet` : à cet endroit) |
| `--stalk=mist_stag,12,back` | Développement : pose ce monstre à 12 m devant le héros, de dos (`back`) ou de face (`front`) |
| `--quality=light` `--upscaling=fsr2quality` `--smoothing=taa` | Développement : finesse, définition et anticrénelage, sans rien enregistrer |
| `--brightness=1.3` | Développement : luminosité du monde, sans rien enregistrer |
| `--language=english` | Développement : langue du jeu (`french`, `english`), sans rien enregistrer |
| `--missing-texts=oublis.txt` | Développement (en anglais) : écrit en quittant les textes affichés sans traduction |
| `--water=70` / `--global-light` | Développement : au bord de l'eau, vue tournée d'autant ; allume la lumière globale |
| `--rendering-driver d3d12` (avant `--`) avec `--hdr` | Développement : sortie HDR, sans rien enregistrer |
| `--show=quality` / `--show=slow` | Développement (avec `--disable-vsync`) : mesure les finesses, ou ce que coûte chaque sorte d'objet |
| `--foliage=Sparse` / `--no-global-light` | Développement : herbe (`None`, `Sparse`, `Full`) ; éteint la lumière globale ; sans rien enregistrer |
| `--show=landmark:1:4` / `--show=blows` | Développement : face à un grand repère (n° 0 à 4), à quatre dalles ; six victimes frappées par six armes (`blows:eyes` : paupières closes) ; `--combat-zoom=8` : un combat vu de près |
| `--show=stash` | Développement (avec `--house=family --give-loot`) : le coffre de la maison |
| `--weather=rain` / `--season=autumn` | Développement : fige le temps (`clear`, `rain`, `fog`, `storm`, `snow`) ou la saison |
| `--festival=summer` | Développement : c'est jour de fête (`spring`, `summer`, `autumn`, `winter`), avec `--hour=` et `--season=` |
| `--show=works_open` | Développement : les chantiers du village (`works_building`, `works_done` ; `_dyke`, `_house`, `_square`, `_stall` choisit la vue) ; `--show=feast` montre la fête |
| `--story=histoire:choix,choix[:open]` | Développement : rejoue ces choix et place le héros devant la scène suivante (`:journal` ouvre le carnet) |
| `--text=120` / `--colors=green` | Développement : taille des textes, correction des couleurs |
| `--show=sell` / `--show=split` | Développement : « combien ? » chez le marchand, ou pour séparer une pile du sac |
| `--pad` | Développement : montre les aides de la manette, sans manette |
| `--press=E,Down` | Développement : appuie sur ces touches l'une après l'autre |
| `--tutorial` | Développement : commence par la formation (automatique pour une nouvelle partie lancée depuis le menu) |
| `--lesson=Strike` | Développement (avec `--tutorial`) : le combat guidé se joue seul et s'arrête à ce geste (`Place`, `Ready`, `Walk`, `Strike`, `Validate`, `Press`, `Parry`, `Finish`) |
| `--review-lessons` | La copie jouable de l'auteur : « CONTINUER » remontre d'abord la formation si `Tutorial.Version` a monté (partie à part, rien n'est écrit). Avec `--save-slot=n_x --probe=review`, le contrôle |
| `--detect` | Développement : mesure l'image et choisit la finesse derrière l'écran de chargement, sans rien enregistrer |
| `--hall[=x,z,lacet]` | Développement : démarre dans le hall de la guilde (`--rush` : les groupes vont et viennent plus vite) |
| `--board[=read/take/other]` | Développement : démarre devant le tableau de quêtes ; lire un papier, l'arracher, ou voir quelqu'un se servir (au ralenti) |
| `--rank-points=12` | Développement (avec `--board`) : ajoute des points de guilde, pour voir l'encart du rang se remplir |
| `--tavern[=x,z,lacet[,distance]]` | Développement : démarre dans la taverne du village ; avec une distance (aussi pour `--hall`), la caméra regarde la salle de près, sans le héros |
| `--house=lieu[=x,z,lacet[,distance]]` | Développement : démarre dans cette maison (`home_1` à `home_4`, `family`) ; avec `--hour=22`, on voit qui y est à cette heure |
| `--brawl[=s]` | Développement (avec `--hall` ou `--tavern`) : une bagarre éclate, suivie par la caméra, figée au bout de `s` secondes |
| `--move=geste[,s]` | Développement (avec `--hall` ou `--tavern`) : toute la salle fait le même geste (`Eat`, `Pour`, `RollDice`, `Read`…), figé au bout de `s` secondes |
| `--talk=scène[,s]` | Développement (avec `--hall` ou `--tavern`) : toutes les tables jouent la même scène (`Chat`, `Story`, `Quarrel`, `Toast`, `Secret`, `Music`, `Quiet`), figée au bout de `s` secondes |
| `--bard` | Développement (avec `--hall`) : le barde finit son air, la salle applaudit |
| `--counter` | Développement (avec `--hall`) : face à la réceptionniste, deux quêtes en cours |
| `--aerial=C:/dossier [--aerial-part=1/3]` | Développement : photographie le monde entier vu du ciel, sans brouillard (avec une fenêtre) ; ensuite `Tools/assembler_vue_du_ciel.ps1` recolle les carreaux |
| `--map[=N]` | Développement : déplie la carte du monde (N : cases supposées déjà explorées autour du départ) |
| `--journal[=empty\|met]` | Développement : ouvre le carnet, garni, vide, ou à la page des rencontres |
| `--gesture=copper_earring` | Développement : joue un geste à la première personne (une recette, ou `dress` pour panser), ou la cueillette au ralenti (`gather`) |
| `--rack[=arme]` | Développement : ouvre le râtelier d'essai de la formation, ou essaie tout de suite une arme (`battle_axe`…) |
| `--fall` | Développement : ouvre le choix du retour après une défaite |
| `--show=waking:Guild:2` | Développement : la scène du réveil (`Guild`, `Inn`, `Hamlet`, `Healer`), figée après deux secondes |
| `--slots` | Développement : ouvre le choix des emplacements de sauvegarde au menu |
| `--help-chance=N` | Développement : chance (en %) qu'un groupe voisin propose son aide |
| `--probe` | Sondes de test : le jeu se contrôle seul (données, formation, menus à 4 formats d'écran, commerce, marche, combat, retour) et se ferme avec le code 1 en cas d'échec. `--probe=1` à `7` en font chacun une part, à lancer en même temps (trois ou quatre à la fois) |
| `--overlaps=1/3` | Développement : visite tous les lieux du monde (un tiers ; lancer les trois ensemble, sans fenêtre) et écrit ce qui se traverse ou flotte |
| `--balance` | Développement : mesure les combats du début de partie (vraies données, IA des deux côtés, 60 combats par case) et les écrit dans la console. `--balance=habits` (ou `habits1` à `habits4`, un quart chacun) observe le comportement de chaque espèce. `--balance=foes` (ou `foes1` à `foes4`) et `--balance=alpha` en font chacun une moitié, `--balance=dungeon` mesure les donjons salle par salle. `--balance=ladder` (ou `ladder1` à `ladder4`) mesure tous les niveaux jusqu'au dragon, `--balance=weapons` compare les armes. `--balance=world` fait vivre le monde 400 jours et écrit populations, alphas et prix |
| `--settlement=N` | Développement : place le héros au village N (0 : le premier, 1 : Combegrise, 2 : la capitale) ; `--hamlet`, `--hall` et `--tavern` parlent alors de celui-là |
| `--signpost=N` | Développement : place le héros devant un écriteau de la route de la capitale (0 à 5) |
| `--show=scène` | Développement : ouvre une scène pour la voir (`ruin`, `roll`, `awake`, `table`, `thirteen`, `meals`, `song`, `brawl`, `fists`, `lair`, `den`, `denroom`, `sneak`, `denfight`, `chest`, `cart`, `caravan`, `escort`, `ambush`, `horse`, `ride`, `stable`, `carcass`, et pour les donjons `gate:0`, `dungeon:0`, `dungeonfight:0`, `dungeonend:0`, `gatefull:0`, `dungeoncrew:0`, de 0 à 3 ; `encounter:cold_camp` pour une rencontre ; `fight:open`, `far`, `tired`, `refused` ou `engaged` pour l'icône d'un combat) |
| `--play=3` / `--quit=3` | Développement (depuis le menu) : clique sur « Continuer », ou quitte, au bout de ce nombre de secondes |
| `--away=30` | Développement (avec une partie reprise) : fait comme si le joueur revenait 30 heures plus tard |
| `--crouch` / `--crit` / `--hold-ring=0.6` | Développement : héros accroupi ; tous ses coups critiques ; cercle de maintien figé à cette part |
| `--attacked` | Développement (avec `--fight`) : c'est le monstre qui engage le combat |
| `--credits` | Développement : ouvre l'écran de crédits du menu principal |

## Tests

La logique pure est testée automatiquement :

```
dotnet test
```

Le jeu lui-même est contrôlé par des sondes (`--probe`, dernière étape de `Tools/verifier.bat`).

**Manette** (Xbox, PlayStation, Switch) : branchée, elle marche tout de suite, et l'aide à l'écran nomme ses boutons. En marchant :
sticks pour avancer et regarder, A interagir, B sauter, stick gauche enfoncé s’accroupir, X deck, Y sac, LB quêtes, RB métiers, LT cheval, RT sprinter, stick
droit enfoncé pour le zoom, croix pour rang, collection, méditation et cadre du héros. En combat : LB et RB passent les cartes, RT la cible, A joue
ou marche, B annule, Y valide le tour, LT + croix commande les alliés. Dans une fenêtre : A valide, B ferme. Rôles : `PadMap`.

Plein écran : dans les options seulement (aucune touche, pour ne pas basculer par mégarde). Lancé depuis
l'éditeur, le jeu est enfermé dans l'onglet « Jeu » : il faut y décocher l'intégration de la fenêtre.

## Traduction

Les textes s'écrivent en français dans le code et les données ; l'anglais est dans `Locale/en.po`.
`dotnet run --project Tools/textes` liste ceux qui n'ont pas encore d'anglais (contrôlé par `Tools\verifier.bat`) ;
avec `-- ajouter`, il les met à la fin de la table, à compléter. Un texte technique va dans `Tools/textes/ignores.txt`.

## Structure

```
Isekai/
├─ Scripts/                 Code C# côté Godot (services, affichage, interface)
│  ├─ Core/                 Game (point d'entrée), services, scènes, états du jeu, entrées
│  ├─ Platform/             Steam et mode hors ligne, derrière IPlatformService ; amis derrière ISocialService
│  ├─ Data/                 Classes des ressources éditables (CardResource, MonsterResource…)
│  └─ Presentation/         Monde, combat (animation des événements), interface, caméra
├─ Source/Isekai.Simulation/   Logique pure, SANS Godot : Hex/ (grille, chemins, vue),
│                              Cards/ (cartes, effets, pioche), Combat/ (PD, moral, fuite),
│                              AI/ (IA de combat), World/ (zone d'essai, IA d'exploration, brouillard, vie du monde),
│                              Progression/ (XP et niveaux des cartes et du héros, deck, fatigue),
│                              Heroes/ (apparence du héros), Town/ (guilde : quêtes et rang ; marchand, auberge, bourse)
├─ Tests/Isekai.Simulation.Tests/   Tests automatiques de la logique
├─ Scenes/                  Scènes Godot (.tscn) : World/ (monde et combats), Town/ (hameau visitable), Story/ (introduction, création), UI/
├─ Data/                    Données de jeu (.tres) : Cards/, Combos/, Monsters/, Heroes/ (héros, choix de la création), Story/ (planches), Items/, Quests/, Villages/, combat_rules.tres,
│                            progression_rules.tres, fatigue_rules.tres
├─ Assets/                  Modèles, textures, musique, sons, polices, illustrations de cartes, planches (Story/)
│                            (Models/Generated/ : tous les modèles 3D, originaux, voir CREDITS.md)
├─ Libraries/               Bibliothèques tierces précompilées (Steamworks.NET)
├─ Presentation/            Page de présentation à partager (`Tools/page_presentation.py` en fait un seul fichier)
├─ Tools/                   Scripts Windows : ouvrir l'éditeur, lancer, vérifier ;
│                            matieres.py (métal, cuir, verre… : une table pour tous les modèles, à relancer après en avoir régénéré) ;
│                            generer-modeles.bat (personnages, créatures, armes, décor low poly) et
│                            preparer-modele.bat (allège un modèle de la plateforme IA), scripts dans blender/
│                            (poses.py : attitudes de repos ; allures.py : marche, course, sprint ; combats.py : gestes de combat ; quatre_pattes.py : quadrupèdes ; studio_miniatures.py : images des armes et cartes d'armes, photographiées sur les modèles du jeu ; photos_pour_trismega.py : photos des bêtes, au repos ou en pleine attaque, que trismega redessine en portraits et en cartes ; illustrer_creature.py : portrait et carte d'une créature ; portrait_personnage.py : portrait d'un personnage ;
│                            generer_mains.py et generer_gestes.py : bras, marteau, enclume, bandage ;
│                            generer_capitale.py et batir_capitale.py : modèles, puis scène de la capitale) ;
│                            generer_reperes.py : arbre géant, tour, arche, aiguille, pierres levées, et leurs prises (parcours.py → Data/Climbs) ;
│                            generer_enseignes.py : enseignes des établissements (`--poser` les remet dans les scènes) ;
│                            generer_autels.py : les sanctuaires d’Élumine, sa statue, ses haltes et les petits autels ;
│                            generer_signaux.py : les grands signes des lieux, vus de loin ;
│                            generer_enquetes.py (textes des enquêtes et du chapitre 1) ; mesurer_rythme.py (une partie moyenne, heure par heure) ;
│                            generer_theme.py (thème de l'interface) ; generer_competences.py (arbre de compétences et ses icônes) ; generer_versions.py (deux versions par carte)
├─ Docs/                    Documents de conception (game design, règles techniques, production)
└─ CREDITS.md               Registre des ressources tierces et de leurs licences
```

**Règle d'or de l'architecture** : les règles du jeu vivent dans `Source/Isekai.Simulation`,
sans aucune dépendance à Godot. Elles tournent ainsi sur le serveur dédié et dans les tests.
`Scripts/` ne fait qu'afficher cet état et transmettre les actions du joueur.

## Steam

- En développement, `steam_appid.txt` contient **480** (« Spacewar », l'application de test de Valve).
  Ce fichier ne doit **pas** être livré avec le jeu final.
- **Jouer entre amis** : `SteamSocialService` (amis, invitations) et `SteamTransport` (liaison). Pour une autre plateforme,
  écrire ses propres `ISocialService` et `INetworkTransport` : rien d'autre ne change dans le jeu.
- Avec l'identifiant 480, le jeu doit être déjà ouvert chez les deux joueurs pour s'inviter : Steam lancerait sinon
  « Spacewar » à sa place.
- `steam_api64.dll` est copiée automatiquement à côté de l'assembly du jeu à la compilation.

## Version à donner

`Tools\version-a-installer.bat` fabrique `builds/Isekai/` et `builds/Isekai.zip` : le jeu complet, sans Godot ni .NET à
installer. Les modèles d'export officiels de Godot 4.7.2 .NET sont dans `Documents/GODOT/modeles-export-4.7.2/` (chemin
dans `export_presets.cfg`). `steam_appid.txt` (480) y est joint tant que le jeu n'a pas son propre numéro Steam.

## MCP pour Claude Code (Beckett)

1. Dans l'éditeur Godot : onglet **AssetLib**, rechercher « Beckett », installer la version **Lite**.
2. *Projet → Paramètres du projet → Plugins* : activer **Beckett**.
3. Le plugin écrit `.mcp.json` à la racine : Claude Code le détecte au lancement suivant.

## Skills pour Claude Code

Dans `.claude/skills/`, chacune avec sa licence : `godot-shaders`, `rendering-pipeline`, `particles-vfx`,
`blender-core`, `blender-asset-qa`. Outils de développement, à exclure des exports du jeu.
