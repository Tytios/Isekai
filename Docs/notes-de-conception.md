# Futur Jeu : notes de conception

Document vivant. Mis à jour au fil des échanges. Dernière mise à jour : 16 décembre 2026.
Voir aussi : `plan-de-production.md` pour les assets à créer.

## 1. Vision

RPG inspiré des isekai : un aventurier part de rien et monte lentement. Chaque progrès doit se mériter et donc faire plaisir. Le joueur peut tout faire. Il n'y a ni classe ni archétype imposés. Chaque engagement doit être réfléchi (fatigue, moral, fuite coûteuse). Le joueur s'inscrit dans un monde d'aventuriers : guilde, rang, groupes d'aventuriers.

Inspirations revendiquées : Dofus et Waven (combat tactique au tour par tour, sorts), Ragnarok Online (cartes de monstres rares qui changent vraiment le personnage), Slay the Spire (deck, cartes de statut imposées par les ennemis), les guildes d'aventuriers des isekai (rangs, quêtes, groupes).

## 2. Répartition des rôles

- **Joueur / auteur** : lore, univers, assets 3D low poly, direction, playtests.
- **Claude** : code, systèmes, outils, architecture, intégration, documentation technique, planification de la production (quoi créer, en quelle quantité, à quelle étape).

## 3. Choix techniques

- **Moteur** : Godot 4 (gratuit, licence MIT). Langage principal : GDScript. Parties lourdes (pathfinding de masse, simulation du monde) basculables en C# ou en C++ (GDExtension) si le profilage le justifie.
- **Pilotage de l'éditeur par Claude (MCP)** : plusieurs serveurs MCP gratuits existent. À tester sur le PC fixe :
  - Coding-Solo/godot-mcp : lance l'éditeur, exécute le projet, récupère les logs de debug. Installation : `claude mcp add godot -- npx @coding-solo/godot-mcp`
  - tomyud1/godot-mcp : plugin éditeur (AssetLib : « Godot AI Assistant tools MCP ») avec accès direct aux scènes, nœuds et scripts. Installation : `claude mcp add godot -- npx -y godot-mcp-server`
  - Autres pistes : beckettlab/beckett-godot-mcp (tout en GDScript, peut voir et tester le jeu), GoPeak.
  - Même sans MCP, Claude peut travailler, car les fichiers Godot (.tscn, .gd, .tres) sont du texte.
- **Budget** : gratuit au maximum.
- **Données** : toutes les cartes, équipements, monstres et quêtes sont décrits dans des fichiers de données (ressources Godot .tres ou JSON), pas en dur dans le code. L'auteur peut en ajouter et les équilibrer sans programmer.

## 4. Gameplay de base

- 3D sur une grille hexagonale.
- **Exploration (décidé)** : en temps réel, déplacement lent à pied, sur de grandes dalles : librement au clavier (ZQSD, relatif à la caméra) ou de dalle en dalle au clic. La dalle où se trouve le héros compte pour les règles (perception, brouillard, fatigue, combat). Marcher sur la dalle d'un monstre, c'est l'attaquer (avec l'initiative), même un monstre bien plus faible qui fuirait. Les montures et transports (à concevoir plus tard) accélèrent les trajets et deviennent donc une vraie récompense.
- **Combat** : tour par tour, instancié localement (voir §8 et §12). Toujours joué : pas de victoire automatique, même contre un monstre beaucoup plus faible (décidé, voir §7.9).
- **Boucle de jeu** : prendre des quêtes à la guilde, se préparer et se reposer en lieu sûr (deck, équipement, fatigue) → partir en exploration → choisir ses combats → revenir ou camper pour récupérer, s'adapter et rendre ses quêtes.
- Note technique : le GridMap de Godot est carré. Il faudra une grille hexagonale 3D maison (coordonnées axiales ou cubiques, pathfinding A* sur hexagones).

### 4.1 Ressenti et dynamisme, le « juice » (décidé le 16/12/2026)

Constat de l'auteur : le jeu est trop mou. Il manque de réponse immédiate, surtout en combat. Chaque action doit être lisible et satisfaisante.

- **Impact d'un coup**, à empiler :
  - arrêt sur image (hitstop) de 60 à 100 ms ;
  - tremblement de caméra proportionnel aux dégâts (un coup préparé ou un critique secoue plus fort) ;
  - flash blanc et léger recul de la cible ;
  - chiffres de dégâts qui jaillissent et rebondissent, avec des couleurs distinctes (dégâts, bloc absorbé, poison) ;
  - particules d'impact : étincelles, poussière, gouttes de slime.
- **Sons (SFX)** : chaque coup superpose attaque, impact et cri, avec une légère variation de hauteur à chaque fois pour ne jamais sonner pareil.
- **Rythme** :
  - animations de base plus rapides ;
  - les monstres qui ne se gênent pas jouent en même temps ;
  - option de vitesse ×2.
- **Exploration** : la marche lente (§4) contribue à l'impression de mollesse. Piste à trancher plus tard : déplacement plus rapide sur les zones déjà explorées, ou course qui coûte de l'endurance.
- Tous les réglages sont des données (intensité du tremblement, durée de l'arrêt sur image, vitesse), avec une option pour réduire les tremblements (confort).

## 5. Monde et rendu (décidé)

- Monde découpé en très grands chunks de tuiles hexagonales, chargés et déchargés autour des joueurs (streaming, en arrière-plan sur un thread).
- Brouillard de guerre partout, sauf dans les villes et villages.
- Godot convient pour ce type de jeu (low poly, peu de calcul par image). Points à surveiller :
  - Nombre d'objets dessinés : fusionner le terrain de chaque chunk en un seul mesh. Utiliser MultiMeshInstance3D pour les éléments répétés (arbres, rochers, herbe).
  - Distance d'affichage : LOD automatique de Godot 4, plages de visibilité (visibility ranges), occlusion culling dans les villes.
  - Brouillard de guerre : une texture d'exploration par chunk, lue par un shader. Pas un objet par case.
    - Prototype : vue de 5 cases avec ligne de vue (arbres et collines cachent ce qui est derrière). Cases jamais vues : noires ; déjà vues : voilées, terrain connu mais monstres cachés. En combat, tout le terrain du combat est révélé.
  - Simulation : complète près des joueurs, statistique ailleurs.
- À définir : taille d'un chunk, nombre de chunks chargés autour d'un joueur, statut des villes (chunks spéciaux ou scènes à part).

### 5.1 Un monde sans tuiles, vivant jour et nuit (23/12/2026, demandé par l'auteur)

- **Exploration sans dalles visibles** : un seul terrain continu, avec le brouillard de guerre. Les hexagones restent en coulisse (chunks, brouillard, repaires) et n'apparaissent qu'en combat.
- **Caméra** plus basse et tournante, derrière l'épaule du groupe. Le héros caché derrière un mur ou un arbre se voit en silhouette bleue.
- **Rien ne flotte (25/12/2026, demandé par l'auteur)** : tout ce qu'on pose au sol (entrées, ruines, carcasses, feu de camp, plantes) cherche une place au sec et à plat sous toute son emprise (`TerrainRelief.FindFooting`, via `Grid.SetDown`). Tout nouvel objet du monde doit passer par là.
- **Cycle jour-nuit** : ambiances dans `Data/atmosphere.tres` (lumière, brume, étalonnage). À la tombée du jour, lampadaires, fenêtres et lanterne du héros s'allument, feux follets et lucioles apparaissent.
- **Commandes** : déplacement au clavier (désactivable) ou au clic ; chaque touche se change dans les options ; AZERTY ou QWERTY détecté, et modifiable.
- **Carte du monde** (touche M, 24/12/2026, demandé par l'auteur) : la vue passe dans les yeux du héros, qui déplie un parchemin à deux mains. On y voit ce qu'il a exploré (forêts, collines, eaux, chemins, ruines, camp, hameau) ; tout le reste est sous une brume d'encre. Glisser ou ZQSD pour déplacer, molette pour approcher. Ce qui a été exploré est gardé dans la sauvegarde (`CellRuns`).
- **Rien ne pousse dans les bâtiments** : ni sur le sol du centre de formation, ni dans le hameau.
- **Cueillir prend un instant** : le héros s'agenouille, fouille les feuilles, tire, regarde et range. Il ne peut rien faire d'autre pendant ce temps.
- **L'équipement porté se voit** sur le personnage, armes et vêtements (§6.3) : armes rangées (fourreau, dos, carquois) en exploration, en main au combat, et en aperçu dans le sac.

### 5.2 Donjons (25/12/2026, demandé par l'auteur, réalisé)

Des lieux fixes du monde, chacun à sa distance du départ, avec ses murs, ses occupants, son maître et son histoire. Fiches dans
`Data/Dungeons/`, règles dans `Dungeons`, plan dans `DenPlan`.

| Donjon | Distance | Niveau | Salles | Occupants |
|---|---|---|---|---|
| Les Caves du Vieux-Moulin | 5 | 3 | 3 | Gobelins, Grand-Panse |
| Le Puits des Fileuses | 9 | 9 | 4 | Tisseuses et molosses, la Doyenne |
| La Garnison oubliée | 12 | 12 | 5 | Soldats déchus, le Capitaine de garde |
| Les Forges d'en bas | 16 | 19 | 5 | Hauts orcs, Tenaille-et-Marteau |

- On y marche, on s'y cache et on s'y bat comme dans un repaire. On remonte quand on veut.
- **Une salle vidée le reste**, même en sortant et en quittant le jeu. Huit jours après la dernière, d'autres s'installent, un peu
  plus forts à chaque fois (quatre niveaux au plus).
- Au fond : le maître et un coffre, deux fois mieux garni la première fois, et ce que le lieu a à raconter.
- On les trouve en marchant ou par les tavernes ; l'entrée est alors sur la carte. Aucune bannière.
- **Ils se remplissent (idée de l'auteur, 25/12/2026)** : un donjon laissé tranquille se peuple peu à peu, jusqu'à un plafond. On
  l'entend au porche avant que cela n'arrive ; ensuite, ils sortent par petits groupes et rôdent autour (six dehors au plus, jamais
  dans un village). Pas d'explosion soudaine. Les derniers venus sont maigres : une salle bondée est plus dure, pas imbattable.
- **Le monde corrige** : la guilde affiche un contrat pour éclaircir, et des groupes y descendent sans nous. On peut les croiser en
  bas, discuter, les rejoindre ou les laisser. Ils vident des salles, mais laissent le maître et le coffre au héros.
- **Un contrat unique par histoire** : quelqu'un attend l'objet au fond du coffre (l'ardoise, les trois casques, le registre, la lame).
  Personne d'autre ne le prend, et il ne revient jamais (`Once`).
- **La carte du maître** : Coup de panse, Toile de la Doyenne, Toujours pas de relève, Marteau et tenaille. Nulle part ailleurs.
- **Le maître a son grand coup (26/12/2026, validé par l'auteur, réalisé)** : dès le deuxième tour, des cases rougissent, avec le nom
  du coup. Il tombe au tour suivant du maître, sur qui s'y trouve encore. Dans le vide, le maître perd son souffle : la moitié de ses
  PD au tour d'après. C'est le moment de frapper.
- **À la moitié de ses PV, il se fâche** : le sol change (gravats, toiles, feu), le coup prend une autre forme et revient plus souvent.
  Poids de Grand-Panse, soie de la Doyenne, ligne du Capitaine, enclume de Tenaille-et-Marteau. Un maître ne fuit jamais.
- Équilibre mesuré par `--balance=dungeon`. Règles dans `Depths` et `CombatSession.Masters`.
- **Des passages de côté (26/12/2026, validé par l'auteur, réalisé)** : à deux ou trois fourches, on choisit d'aller voir ou de
  continuer. Leur place ne change pas ; ce qu'on y trouve, si, chaque fois que d'autres s'installent. Règles dans `Dungeons.Sides`.
  - **Un coffre gardé**, toujours un par donjon : un gardien coriace, souvent à deux. Entre une salle ordinaire et une salle
    bondée. Des pièces, et une chance sur deux d'une pièce rare qu'on n'a pas (§7.19).
  - **Quelqu'un de blessé** : le soigner, passer son chemin ou lui prendre sa bourse. Le village en parlera, dans les deux cas.
  - **Des braises** : souffler un peu. Une fois sur quatre, celui qui avait fait le feu revient.
  - **Une fissure** : elle débouche dans l'antre, sur le côté, dans le dos du maître : de quoi frapper le premier, ou filer.
- **Jamais en ligne droite (30/12/2026, demandé par l'auteur, réalisé)** : chaque donjon a au moins une **seconde route**, une
  vraie salle à côté d'une autre, qui rejoint le couloir d'après. On passe par l'une ou par l'autre, ou on vide les deux. Au
  bout : le coffre gardé, un blessé, des braises, ou la fissure. Les autres fourches restent des culs-de-sac.
- **Ils viennent voir (30/12/2026, demandé par l'auteur, réalisé)** : sous terre comme dehors, un bruit seul ne donne plus
  l'alarme. Le garde marche jusqu'à lui, regarde trois secondes, puis retourne à son poste. S'il voit le héros, toute la salle
  se lève. Surpris loin de sa salle, il se bat **seul** : faire du bruit devient un outil.
- **Un maître ne couvre personne (30/12/2026)** : on touche celui qu'on vise. Les autres grosses bêtes couvrent encore leurs
  voisins une fois par tour ; viser un protégé dit d'avance qui prendra le coup.
  - Le coffre du fond s'ouvre dès que le maître est tombé, même si l'on a évité une salle.
- **Deux donjons à règle propre (27/12/2026, validé par l'auteur, réalisé ; noms et textes provisoires)** :
  - **La Citerne du Péage** (niveau 17) : à partir du troisième tour, l'eau gagne une couronne de cases par tour, du bord vers le
    milieu. Les cases menacées se voient un tour avant. Qui s'y trouve est repoussé au sec et perd des PD. Le milieu, surélevé, reste sec.
  - **La Carrière éteinte** (niveau 5) : on ne voit qu'à deux cases. Un ennemi hors de la lumière **n'est pas dessiné du tout** :
    monter la luminosité n'y change rien. On entend seulement que quelqu'un est là. Pas de torche à chercher : une lanterne pend au
    porche, on la prend en descendant. Passer à côté d'un brasero l'allume.
  - Chaque salle de combat suit sa règle (`RoomRule`, `CombatSession.Rooms`), aussi pour les ennemis et pour la partie à deux.
- **À deux (partie en ligne, 25/12/2026)** : l'ami peut rejoindre le héros en bas, dans un donjon comme dans un repaire.
  - Il marche librement et voit les mêmes salles, les mêmes gardes et leur vigilance. Chacun peut se faire repérer, chacun peut frapper dans le dos.
  - Un combat engage toujours les deux, où que soit l'autre. L'ami y joue lui-même son héros (§12).
  - Expérience partagée ; butin, noyaux et objets du coffre tirés au sort entre tous ; pièces du coffre à parts égales. L'objet de l'histoire et la carte du maître restent à celui qui mène la partie.
  - L'ami peut remonter seul. Quand l'hôte remonte ou tombe, l'ami remonte aussi. S'il tombe, il se réveille au village.
  - Les monstres abattus ensemble comptent aussi pour les contrats de chasse de l'ami. Ses contrats de donjon, eux, n'avancent pas encore.

### 5.3 Météo et saisons (26/12/2026, validé par l'auteur, réalisé)

- Le temps se déduit de la graine et de l'heure : rien à sauvegarder, et le même ciel chez l'ami qui joue avec nous. Il
  change toutes les six heures de jeu ; une saison dure sept jours. La première journée et demie est toujours belle.
- **Pluie** : on entend et on flaire moins le héros ; le feu ne court pas et meurt dans le tour.
- **Orage** : le tonnerre couvre les pas ; éclairs doux, un à la fois, jamais de clignotement.
- **Brouillard** (nuit et matin) : on voit le héros de deux fois moins loin. C'est de l'eau en suspens, sans menace.
- **Neige** : l'effort fatigue moitié plus vite ; en hiver, un cinquième de plus même par beau temps.
- Sous un toit ou sous terre, rien ne change. L'écran dit en une ligne ce que le temps change, et se tait quand il fait beau.
- Les habitants annoncent le temps qui vient, et ils ne se trompent jamais : on peut attendre la pluie pour chasser.
- Essais : `--weather=rain|fog|storm|snow`, `--season=winter`…

### 5.4 Lumière et image (26/12/2026, demandé par l'auteur, réalisé)

Embellir sans ajouter un polygone ni refaire une texture : dans un style à facettes, c'est la lumière qui fait le modelé.

- **Une ambiance qui a un haut et un bas** : le ciel éclaire d'en haut, le sol renvoie un ton chaud. Même à l'ombre, chaque facette a le sien.
- **Le ciel se voit** : la brume couvre la terre, plus le ciel. Cimes en silhouette, couchers de soleil, étoiles. Le plein jour est
  franchement lumineux ; la nuit et les donjons n'en paraissent que plus sombres.
- **Un ciel à facettes (27/12/2026)** : nuages en grands plans comme le décor, soleil et lune à dix pans, étoiles et bande plus dense.
  Il suit l'heure et la météo ; écrit pour le jeu (`world_sky.gdshader`), aucun ciel tout fait. Coût : 0,5 ms au pire en 1080p.
  En baissant la caméra jusqu'au sol, on lève les yeux vers lui.
- **Des matières qui se distinguent** : une seule table pour tout le jeu (`Tools/matieres.py`), par nom de matière : métal, cuir, bois ciré,
  ardoise, verre, cheveux. À relancer après avoir régénéré des modèles.
- **Contre-jour** : une lumière qui suit la caméra et n'éclaire que les personnages et les monstres, par-derrière. Discret de jour.
- **Donjons** : air léger, halos autour des feux, haut des murs qui se perd dans le noir. Les cases restent lisibles en combat.
- **L'eau reflète** ce qu'on voit à l'écran, et le ciel ailleurs.
- **Une ambiance par lieu** (`PlaceLookResource`, dans `Data/atmosphere.tres`) : bois, village, capitale, intérieurs, chaque donjon, chaque
  mauvais coin. Teintes, contraste, coins sombres et couleur du contre-jour ; on passe de l'une à l'autre en douceur.
- **Flou d'arrière-plan** : en dialogue, dans les fenêtres, sur le coup fatal, et un bref regard sur le maître qui annonce son grand coup.
  Jamais en marchant ni pendant qu'on lit les cases. Se coupe dans les options.
- **Lumière globale (SDFGI), en option, éteinte par défaut** : la lumière rebondit sur le décor. Dehors seulement : sous un toit ou sous
  terre, elle noircissait les personnages.
- **Luminosité au choix** (gamma, 70 à 160 %) : ouvre surtout les ombres, sur le monde seulement ; l'interface ne bouge pas. En pause, le
  voile du menu s'efface pendant qu'on règle.
- **Réglages selon l'ordinateur (31/12/2026, demandé par l'auteur)** : au tout premier départ, derrière l'écran de chargement, le jeu mesure
  l'image et descend de « fine » jusqu'à ce qu'elle coûte moins de 11 ms (`GraphicsLadder`, `GraphicsDetector`). On mesure, on ne lit pas le nom de la
  carte. Un réglage fait à la main n'est plus jamais changé ; « DÉTECTER », dans les options, recommence la mesure.
- **Définition au choix, jamais imposée** : entière par défaut ; FSR 2 (deux niveaux) pour une carte qui peine ; supérieure (×1,25, puis
  réduite) pour les bords les plus propres. Avec MSAA ×4, c'est le plus beau réglage. MSAA ×8 n'apportait rien de visible, TAA floute.
  À 2K sur une RX 9070 XT, village : entière 226 images par seconde, FSR 2 267, supérieure 135, tout au maximum 112.
  Ni DLSS, ni FSR 3 ou 4, ni génération d'images dans le moteur.
- **Options en onglets** : jeu, image, son, lecture, commandes ; LB et RB, ou Page haut et Page bas, passent de l'un à l'autre.
- **Langues** : français et anglais, au choix dans les options ; la première fois, celle de l'ordinateur. Le jeu s'écrit en français, la
  traduction se fait à l'affichage (`Phrasebook`, table `Locale/en.po`) : textes, affiches et cartes changent aussitôt. Les noms propres
  restent, sauf ceux qui veulent dire quelque chose. Le texte ne dit jamais le genre du héros, dans les deux langues.
- **Pas de ray tracing** : Godot 4.7 n'en donne que les briques, il faudrait écrire tout l'éclairage, pour un gain faible sur des surfaces
  mates. À revoir si Godot le propose un jour tout fait.
- Chaque effet suit la finesse choisie. Mesure : `--show=quality`.
- **Un monde plus vivant de jour** (30/12/2026, demandé par l'auteur) :
  - Matin doré, midi franc, soir orangé ; les ombres restent douces, jamais bleu d'encre.
  - Touffes, fleurs par nappes, feuilles mortes et cailloux ; l'herbe se couche sous les pas. Écume, ronds et reflets sur l'eau.
  - Un coup laisse voir l'arme (sillage) et ce qu'elle touche (pierre, os, étincelles), avec une lueur pour la magie.
  - Les capes flottent, les yeux clignent.
  - **Grands repères** : arbre géant, tour, aiguille, pierres levées, visibles de loin et à bonne distance les uns des autres. Ni nom, ni histoire.
  - **Tout se règle** (Options, Image) : herbe aucune, clairsemée ou fournie ; eau vivante ; éclats de combat. La finesse légère coupe
    l'herbe et l'eau vivante d'elle-même.
  - En 2K, finesse fine et lumière globale (RX 9070 XT) : marche 138 images par seconde, combat plus de 180 ; finesse légère, 207 en marchant.

### 5.5 Les sons du monde (26/12/2026, validé par l'auteur, réalisé)

- On entend où l'on est : oiseaux le jour, grillons et chouettes la nuit, cigales l'été, feuillages selon les arbres et le vent,
  rivière quand on s'en approche, gouttes et souffle sous terre, marteau du forgeron à ses heures, cloche du beffroi.
- Ce qui joue se calcule (`Soundscape`) d'après l'heure, la saison, le temps et ce qui entoure le héros. Un combat baisse tout.
- Volume à part dans les options, « NATURE ET LIEUX ».

### 5.6 Donner envie d'aller voir : la référence est Zelda (01/01/2027, demandé par l'auteur, **réalisé dans tout le monde**)

« C'est pour moi la référence de l'open world à suivre. » On suit ses principes, jamais ses images ni ses lieux.

**Sources.** La conférence « Field Level Design in Breath of the Wild » (CEDEC 2017, Fujibayashi et Yonezu, Nintendo) n'a pas de document officiel
public. Comptes rendus : Famitsu, 4Gamer, Denfaminicogamer, Nintendo DREAM, traduction de Matt Walker. Deux mémoires techniques en tirent une méthode :

- *Field Level Design in … Breath of the Wild: Deriving Principles, Tools and Methods* (collab.dvb.bayern, Masterarbeit) : elle mesure la visibilité d'un lieu
  (surface vue, divisée par la distance) et classe les lieux, du plus visible au moins visible ;
- Raúl Martín, *Level Design Guidelines Applied to Procedural Open-World Games* (Göteborg/Chalmers, 2026) : les mêmes règles dans un monde fabriqué par le calcul.

Aucune taille en mètres n'est publiée : les nôtres viennent de nos propres mesures.

**Leurs quatre idées.** *L'attraction* : un lieu utile se voit de loin ; la nuit, ce qui brille gagne. *Le triangle* : le grand sert de repère, le moyen cache
puis dévoile, le petit donne du rythme. *La chaîne* : d'un lieu, on en voit toujours un autre. *La mesure* : compter, au lieu de croire.

**Ce qui est dans le jeu** (`Wayside.cs`, `WorldController.Wayside.cs`, modèles de `generer_signaux.py`) :

1. **Un signe par lieu**, de 20 à 25 m, plus haut que les arbres, visible avant d'être découvert, sans nom ni marque sur la carte : arbre griffu (donjon),
   tour de guet penchée (village mort), pignon (ruine), un objet par petit dieu. Un village habité fume. Portée selon l'importance : 200 m un autel, 340 m un donjon, 380 m un grand repère.
2. **Une lueur par genre, la nuit** : rouge donjon, or autel, vert pâle village mort, violet ruine, rose gisement, vert vif verger, blanc passage, orangé village. Jamais le bleu d'éveil.
3. **Cacher puis dévoiler** : une butte de 5 m devant les donjons, ruines, gisements, vergers et passages quand ni bois ni colline ne les cachent déjà et qu'il y a la place (9 buttes). D'une butte ou d'une colline, on voit deux dalles plus loin, par-dessus les arbres.
4. **Moins d'autels** : trois par petit dieu au lieu de sept environ. À leur place, 4 **gisements** (fer et pierre de lune), 3 **vergers** (fruits et herbes, un létchi rare) et 2 **passages** reliés entre eux. 48 lieux au lieu de 59, ruines comprises.
   La bête marquante existait déjà : une par région.
5. **Monter voir loin** : on grimpe sur les cinq grands repères, tous différents. Du sommet, tout le pays alentour s'inscrit sur la carte, sauf les lieux : ils y font un trou.
   - **Sauter** (Espace, B à la manette) : partout hors combat. Saut d'1,35 m, qui pardonne : pressé un peu tôt ou un peu tard, il part quand même ; une prise manquée de peu se rattrape.
   - **Un parcours par repère**, vingt à quarante secondes, 18 à 31 prises : champignons et liane de l'arbre géant, planches de la tour, corniches de l'aiguille et de l'arche, escalier de dalles du cercle.
   - **Tomber ne coûte rien** : trop bas, un battement de rideau ramène à la dernière large prise. Ni blessure, ni chrono. En grimpant, les bêtes ne t'atteignent pas.
   - **En haut, un coffre, une seule fois** : matières rares et pièces (collier de bois, cristal de mana, charme lunaire, cristal de givre…), jamais de carte. Ce qu'on y laisse y reste.
   - **Sommet atteint, chemin connu** : ensuite, E au pied remonte d'un geste. Un ami en visite a ses propres sommets et ses propres coffres.
   - Les prises sont bâties avec le modèle (`Tools/blender/parcours.py`) et écrites dans `Data/Climbs` : un saut impossible arrête la génération. Règles : `Climbing.cs`.
6. **Mesurer** : un contrôle permanent compte, de chaque lieu, combien d'autres signes dépassent. Moyenne : 6. Un seul autel, au fond des bois, n'en voit aucun. Le journal de partie, qui reste sur l'ordinateur, dira où l'on va vraiment.

Partie déjà commencée : les autels gardés n'ont pas bougé, les autres ont disparu.

## 6. Progression

- Sans classe : toutes les compétences sont accessibles à tous.
- **Trois progressions séparées (décidé)** :
  - **Niveau du personnage** (XP principale) :
    - chaque niveau augmente les PV ;
    - certains paliers de niveau augmentent les PD maximum par tour ;
    - chaque palier de niveau ajoute 1 emplacement de deck (3 au départ, 20 au maximum, voir §7.1).
  - **Niveau de chaque carte**, gagné en l'utilisant (voir §7.2). C'est le cœur de la progression lente et de la spécialisation.
  - **Rang d'aventurier**, gagné en réussissant des quêtes de la guilde (voir §10).
- **Spécialisation par l'usage (décidé)** : le personnage se spécialise par les cartes qu'il emporte et utilise, et par les branches d'évolution qu'il choisit (§7.2), ainsi que par des compétences spéciales ou un entraînement qui modifient les règles de base (ex. conserver des PD d'un tour à l'autre, fatigue plus lente).
- **Synergies** : combiner des familles de cartes pourra débloquer des cartes hybrides.
- À définir : courbe d'XP du personnage, paliers exacts (ex. +1 PD tous les 10 niveaux ?), plafond de niveau.

### 6.1 Équilibre de la fin du jeu (26/12/2026, mesuré, réalisé)

- Après le niveau 15, l'équipement ne progresse presque plus alors que les bêtes doublent de taille. L'expérience prend le
  relais : +7 PV par niveau (au lieu de 3) et +5 % des dégâts de la carte jouée.
- Les cartes montent jusqu'au niveau 10 (5 auparavant). Quelques bêtes trop dures et cartes trop fortes ont été retouchées.
- **Second passage (27/12/2026, mesuré, réalisé)** :
  - Cartes : renforcées, garde de lance, volée, tirs ajustés, balayages, charge, fente, soin ; raccourcies, les rafales de
    dague, de loin les plus fortes. Les familles d'armes gagnent maintenant à peu près autant les unes que les autres.
  - Argent : à partir du niveau 19, une seule quête payait plus que tout ce qui s'achète dans le jeu. Les quêtes de rang A
    paient de 3 000 à 5 000 cuivre (jusqu'à 25 000 avant), celles de rang S de 12 000 à 50 000 (jusqu'à 800 000 avant), et
    les trophées des grandes bêtes suivent. Rien n'a bougé avant le niveau 19.
- **Troisième passage (29/12/2026, armes seules, mesuré, réalisé)** :
  - Le bâton était mesuré sans mana ni sorts, donc à tort trop faible : `--balance=weapons` le mesure aussi « +sorts », et il
    vaut alors les autres. Sans magie il reste l'arme la plus faible, c'est voulu ; ses deux coups gagnent quand même 1 dégât.
  - Épée : Coup droit à 5 dégâts (4 avant). Dague : Rafale à 6 PD (5 avant), car la puissance s'ajoute à chacun de ses coups.
- À remesurer après chaque nouvelle arme, carte ou espèce : `--balance=ladder1` à `ladder4`, `cards1` à `cards4`, `weapons`, `greats`, `money`.

### 6.2 Arbre de compétences (26/12/2026, demandé par l'auteur, réalisé)

- Un point par niveau, à dépenser dans un ciel de 25 étoiles (touche T, ou « COMPÉTENCES » dans la pause). Quatre branches,
  sans classe : **Lame** (frapper), **Rempart** (tenir), **Vent** (bouger, garder ses points), **Débrouille** (porter, trouver, entretenir).
- Coûts de 1 à 3 points, 40 en tout : on ne prend pas tout avant longtemps. Une compétence ouvre la suivante.
- **Ambidextre** (branche Vent, à mi-chemin, 2 points, 30/12/2026) : une arme à une main dans chaque main, voir §7.1 quater.
- On oublie tout gratuitement dans un lieu sûr : essayer ne doit pas punir.
- Aucune annonce : une petite étoile dorée sous le cadre du héros tant qu'il reste un point.
- Mesuré : neuf compétences font passer un combat serré à un combat confortable, jamais un combat perdu à un combat gagné d'avance.
- Règles : `SkillTree`, `Perks` ; données et icônes : `Tools/generer_competences.py`, puis `Data/skill_tree.tres`.

### 6.2 bis Niveaux lents et pouvoirs (28/12/2026, demandé par l'auteur, réalisé)

- **Niveaux de plus en plus lents** (courbe revue le 30/12/2026, décidé avec l'auteur) : en bêtes de son niveau, 12 pour le niveau 2, 38 pour passer du 10 au 11, 75 pour le 40 (12 × racine du niveau). Pas de vraie exponentielle : les derniers niveaux seraient interminables. Une bête plus faible rapporte 80, 55, 35, 20, 10 puis 5 % (1 à 6 niveaux d'écart) ; une plus forte 125 puis 150 %, le plafond, pour qu'on ne chasse pas de loin des bêtes trop fortes. Les cartes suivent les mêmes écarts. Les quêtes rapportent le double d'avant : c'est la voie rapide. Les cartes, elles, montent comme avant : quelque chose progresse à chaque combat.
- **Départ pauvre** : niveau 1, 23 PV, une épée usée à 80 %, ni chapeau ni gants, 3 pièces. On garde 3 cartes de départ : à 2, avec des niveaux aussi lents, on jouerait vingt combats à l'identique.
- **Un pouvoir tous les 5 niveaux**, un parmi trois (`HeroPowers`). Une compétence ajoute un chiffre, un pouvoir change la façon de jouer. Première version **jugée bien trop forte par l'auteur** (une carte gratuite par tour) : règle retenue, **jamais de carte ni d'attaque gratuite**, 1 PD d'économie au plus par effet, et une attaque coûte toujours au moins 1.
- Les compétences qui donnaient trop ont baissé aussi : Curée 1 PD, Ouverture parfaite +1, Enchaînement net +1, Riposte +1, Garde haute 2, Peau dure +3.

### 6.3 Ça se voit : l'équipement, pas le rang (28/12/2026, corrigé par l'auteur, réalisé)

- **Ce que le héros porte se voit sur lui, pièce par pièce** : chaque objet de tenue a son modèle, à l'image de son icône (`Tools/blender/tenues.py`, un maillage « Porte_ » + identifiant par objet, dans les deux corps).
- Sans rien, il a sa chemise, ses chausses et les pieds nus. Sous un chapeau, sa coiffure s'aplatit ; une couronne la laisse libre (`OpenHats`).
- Le changement est immédiat : dans le monde, dans le sac, sur son portrait, et chez l'ami qui joue avec lui (`OutfitMessage`).
- Le **sillage** de la lame dépend de l'arme : rien pour l'épée émoussée du départ, un ruban pour une bonne arme (`WeaponTrail`).
- **Le rang d'aventurier ne change pas l'apparence** (première version refusée par l'auteur).
- Nouvelle pièce de tenue : l'ajouter aussi dans `tenues.py` ; un contrôle signale tout objet sans modèle.

## 7. Système de cartes et règles de combat

### 7.1 Cartes d'action et deck de combat

Ce sont les attaques, sorts et techniques utilisables en combat.

**Sources :**

- **Équipement (décidé)** :
  - Une arme donne de base 6 cartes tant qu'elle est portée. Exemple pour une épée : Coup droit, Revers de la lame, Estoc, Coup préparé, etc.
  - Une arme secondaire ou un bouclier remplace une partie de ces cartes. Exemple : équiper un bouclier remplace 3 des 6 cartes de l'épée par 3 cartes de bouclier (Parade, Coup de bouclier, Garde…).
  - À décider : quelles 3 cartes de l'arme sont remplacées (fixé par l'arme, ou au choix du joueur) ?
- **Monstres (décidé)** : les drops très rares sur les monstres sont des cartes de compétence, qu'on peut mettre dans son deck. Elles doivent être puissantes et marquantes, dans l'esprit des cartes de Ragnarok. Esprit isekai : « Vous avez acquis la compétence Hurlement ! »
  - Prototype : le serpent bleu-venin et la fourmi soldat peuvent lâcher Crachat acide, le loup croc-de-fer Hurlement (5 %). Un tirage par monstre tué, une seule attaque, répétée ; la carte rejoint la collection et se place dans le deck au feu de camp. Réglable dans la ressource de chaque monstre (groupe « Butin »).
  - **Butin ordinaire (prototype en place)** : chaque monstre tué peut laisser des objets (loup : peau 60 %, croc 40 % ×1-2 ; slime : gelée 70 % ×1-2), réglables dans sa ressource (groupe « Butin », liste « Loot »). Ils vont dans le sac, visible au feu de camp et sauvegardé. Pas encore d'usage : artisanat et quêtes de la guilde viendront plus tard (§10).
- **Évolution** : une carte qui a assez d'expérience évolue en une autre (voir 7.2).

**Cartes génériques (décidé)** : les cartes ne sont pas liées à un objet précis mais à un type d'arme (épée à une main, bouclier, arc…). Coup droit est la même carte pour toutes les épées à une main, et son XP est conservée quand on change d'épée.

**Construction du deck (décidé) :**

- Le deck se compose avant le combat, en choisissant parmi toutes les cartes disponibles : cartes de l'équipement porté, cartes de compétence rares obtenues, évolutions.
- Modification du deck uniquement en lieu sûr : en ville, village ou dans un campement. En exploration, on part avec le deck qu'on a préparé.
- **Le campement** : à établir en exploration (objet consommable, kit de camp, ou compétence de survie), hors de portée des monstres, peut-être interrompu par une attaque nocturne. Il sert aussi à se reposer (fatigue, §7.8) et se soigner. Il récupère moins bien que l'auberge.
- **Changer d'arme en exploration** : permis n'importe où.
  - Même type d'arme (ex. épée à une main droppée plus puissante) : aucune carte bloquée.
  - Type différent : le deck composé pour cette arme revient avec elle (depuis le 26/12/2026 ; plus de cartes « mortes »). Une arme jamais portée reçoit un deck de départ. Voir §7.18.
- **Taille du deck** : 3 cartes au départ, puis +1 emplacement par palier de niveau du personnage, jusqu'à 20 cartes maximum. Le deck est un panel de compétences qui s'agrandit avec le personnage.
  - Au départ, on choisit donc 3 cartes parmi les 6 de l'arme.
- **Main de 6 cartes**, complétée jusqu'à 6 à chaque tour (dans la limite des cartes disponibles).
  - La main est aussi encombrée par les cartes de statut (voir 7.3) et les cartes d'Épuisement (voir 7.8).

**Conséquence voulue sur le rythme du jeu :**

- Début de partie (deck de 3 à 6 cartes) : tout le deck tient dans la main, donc toutes ses cartes sont disponibles à chaque tour, limitées seulement par les PD. Les places libres de la main sont celles que les cartes de statut viennent occuper.
- Plus tard (deck de 7 à 20 cartes) : le deck dépasse la main, la pioche aléatoire apparaît, et la composition du deck devient un vrai enjeu.

**Règles de pioche (décidé) :**

- Les cartes non jouées restent en main d'un tour à l'autre.
- Pioche vide : la défausse est remélangée pour former une nouvelle pioche.
- Si la main contient déjà 6 cartes (cartes de statut comprises), on ne pioche rien.
- À confirmer : une carte n'existe qu'en un exemplaire dans le deck.
- À équilibrer : espacement des paliers (17 emplacements à gagner pour passer de 3 à 20 cartes), rapprochés au début puis de plus en plus espacés.

### 7.1 ter Combats courts et dangereux (28/12/2026, demandé par l'auteur, réalisé)

- Les ennemis ont un quart de vie en moins, mais frappent 35 % plus fort, et 1 dégât de plus (`Data/combat_rules.tres` : `Ferocity`, `Bite`). Un combat dure 2 à 4 tours.
- Mesuré au niveau 1, sans parade ni esquive : un gobelin, gagné ; un gobelin et un archer, une fois sur deux ; trois gobelins, presque toujours perdu. Parer et choisir ses combats fait la différence.

### 7.1 bis Une logique par arme (23/12/2026, demandé par l'auteur)

| Arme | Mains | Sa logique | Cartes propres |
|---|---|---|---|
| Épée | une | Équilibrée, 8 à 12 % de critique | voir §7.1 |
| Arc | deux | À distance, 10 % de critique | voir §7.1 |
| **Bâton d'apprenti** | deux | Canalise la magie : +2 par sort ; un vrai coup au contact pour se dégager | Trait arcanique, Boule de feu (zone, brûle), Éclat de givre (engourdit), Égide, Souffle vital, Coup de bâton |
| **Dague de chasse** | une | Beaucoup de petits coups peu chers, 20 % de critique | Piqûre, Rafale (3 coups), Coup dans le dos (+35 % de critique), Pas de côté, Lame empoisonnée, Lancer de dague |
| **Hache de guerre** | deux | Lente, chère, plusieurs ennemis à la fois, +1 dégât | Coup de hache, Fauchage (la cible et ses voisins), Fend-bouclier, Ruée, Manche en travers, Coup de bourreau |

- **Tourbillon** (tous les ennemis autour de soi) : évolution du Fauchage au niveau 3.
- **La magie n'a pas besoin de bâton** : un sort appris se lance toujours. Le bâton (+2) et le grimoire (+1) la renforcent.
- **Main gauche** : bouclier, seconde dague (+10 % de critique, Lames jumelles, Garde de main gauche) ou grimoire (trois sorts), au choix. Deux dagues partagent la même famille : pas de limite de 3 cartes entre elles.
- **Coup critique** : dégâts × 1,5, tiré coup par coup. Le fantôme du tour ne le promet jamais : c'est une bonne surprise.
- Chaque arme a son enchaînement de base, et un second qui se débloque au niveau 2 d'une carte.
- **Acharnement** : après le tour 8, toutes les attaques gagnent 2 dégâts de plus à chaque tour, dans les deux camps. Deux combattants qui parent plus qu'ils ne frappent finissent donc par se départager (`FuryAfterRound`, `FuryPerRound`).
- En combat, la carte affiche les dégâts réels, arme comprise.
- Les nouvelles armes s'achètent au hameau ou se forgent avec le butin des nouvelles espèces.

**La lance** (26/12/2026, validée par l'auteur, réalisée) : l'arme de la bonne distance. Elle touche à deux cases, repousse, traverse
une ligne, et se met **en arrêt** : le premier ennemi qui approche reçoit le coup et s'arrête net. De tout près, elle encombre.
Deux chemins : l'arme de fortune (épieu durci, lance de silex, épieu de veneur) et la lance de garde, chez les armuriers.

### 7.1 quater Dégâts en fourchette, et deux armes (30/12/2026, demandé par l'auteur, réalisé)

- **Aucun coup ne fait toujours le même mal**, ni ceux du héros ni ceux des monstres. La largeur tient à l'arme : dague ±10 %, bouclier 15 %, épée et poings 20 %, lance, bâton et griffes 25 %, arc et magie 30 %, hache 45 %. La moyenne n'a pas bougé.
- La carte, la visée et l'annonce de l'ennemi montrent « 3–5 », jamais un chiffre sûr. Règle : `DamageSpread`.
- **Une arme dans chaque main** demande la compétence Ambidextre. Les deux donnent leurs cartes (trois au plus pour la main droite), mais pas leur force deux fois : c'est plus de choix, pas plus de dégâts.

### 7.1 quinquies Qui est visé, et quand (31/12/2026, demandé par l'auteur, réalisé)

- **Sens horaire** : une attaque ou une compétence qui doit choisir entre plusieurs ennemis prend le premier à partir de midi, dans le sens des aiguilles d'une montre.
- **Coup préparé** : il part au premier ennemi qui vient au contact ; sinon, juste avant que le héros reprenne la main, sur celui qui y est encore.
- **Une bête a du bon sens** : au contact, un loup mord. Il ne recule pas pour hurler, sauf pour couvrir sa fuite.
  De loin, il peut hurler avant de venir au corps à corps (31/12/2026, confirmé par l'auteur).
- **Les bêtes évitent les chemins** (31/12/2026, demandé par l'auteur) : elles vivent, flânent et chassent ailleurs. Celle qui
  poursuit s'arrête au bord et renonce. Seuls les bandits y attaquent :
  tant que leur repaire existe, deux d'entre eux guettent le chemin voisin ; chassés, ils reviennent le lendemain.
- **Le bruit se voit** (31/12/2026) : près d'une créature, une oreille et trois ondes sous le cadre du héros, dehors comme sous
  terre ; rouge si on l'entend. La touche pour s'accroupir est écrite à côté tant qu'il est debout.
- **Bondir** : dans le dos d'un ennemi qui n'a rien vu, E fait bondir le héros sur lui et ouvre le combat par surprise.
  C'est un vrai saut (31/12/2026, geste `Sneak_Leap`) : il se ramasse, s'élance l'arme haute, et le combat s'ouvre quand elle
  s'abat. Sous terre aussi.

### 7.2 Expérience et évolution des cartes (décidé)

- Chaque carte a son propre niveau et sa propre XP, indépendants de l'XP du personnage.
- L'XP de carte est liée au joueur et au type de carte, pas à l'objet.
- **Quatre fois plus lente (29/12/2026)** : environ 18 usages pour le niveau 2, 45 pour le niveau 3 (moitié moins contre plus fort que soi). Un niveau déjà gagné reste gagné.
- Gains d'XP :
  - à chaque utilisation de la carte ;
  - bonus ou malus selon l'écart de niveau avec le monstre affronté (un monstre beaucoup plus faible ne rapporte presque rien) ;
  - bonus pour le coup de grâce : achever un monstre avec la carte.
- Seules les cartes emportées progressent : choisir ses 3 premières cartes, c'est déjà choisir sa spécialisation.
- Montée de niveau : la carte s'améliore (dégâts, coût en PD, portée, effet secondaire).
- Évolution à embranchements : au bout d'un certain niveau, la carte évolue, et le joueur choisit entre plusieurs branches. Exemple : Estoc → Estoc perforant ou Estoc rapide.
- **Deux versions par carte (26/12/2026, validé par l'auteur, réalisé)** : 36 cartes ont chacune deux voies au niveau 3, l'une tournée vers la force,
  l'autre vers la ruse. La couleur de la carte dit la voie choisie, et les enchaînements marchent toujours. Tableau : `Tools/generer_versions.py`.
- Le choix de branche se fait en lieu sûr : la carte est « prête à évoluer » en exploration, et on choisit sa voie au retour.
- Certaines branches ne se débloquent que selon la façon dont la carte a été utilisée (ex. Estoc utilisé souvent depuis une hauteur → Estoc plongeant).
- À décider : l'évolution remplace-t-elle la carte d'origine, ou celle-ci reste-t-elle disponible ? (Prototype : elle la remplace et repart du niveau 1. À confirmer.)

### 7.2 bis Une carte par bête marquante (29/12/2026, demandé par l'auteur, réalisé)

- Battre le chef des bandits, le golem, la Reine, le liche, le géant, l'ancien dragon ou le Rieur donne à coup sûr sa carte. Les grandes bêtes et les maîtres de donjon donnaient déjà la leur.
- Chacune fait ce que rien d'autre ne fait : voler des PD, frapper avec sa parade, échanger les places, attirer, reprendre sa dernière attaque, marcher plus loin, tout repousser. Aucune n'est gratuite.
- Images : photos des modèles 3D (`Tools/blender/illustrer_cartes_betes.py`).

### 7.3 Cartes de statut (imposées par les ennemis), inspiration Slay the Spire

- Certaines attaques de monstres ajoutent des cartes négatives dans la main, la pioche ou la défausse du joueur.
- Exemple : Slime → carte Crachat. Tant qu'elle est en main, elle réduit le déplacement (ex. déplacement 2× plus cher). Pour s'en débarrasser, il faut la jouer en payant des PD (ex. 2 PD) : elle est alors retirée du combat.
- Une carte de statut occupe une place dans la main de 6.
- Autres idées : Entrave (déplacement impossible ce tour), Venin (perte de PV à chaque tour où elle reste en main), Peur (les cartes d'attaque coûtent +1 PD), Toile (se défausse seule après 2 tours).
- Certaines cartes ou compétences du joueur pourront purger ces statuts.

### 7.4 Points de Décision (PD) (décidé, nom provisoire)

Une réserve unique par tour, partagée entre jouer des cartes et se déplacer. C'est ce qui distingue le jeu de Dofus (PA et PM séparés) et de Slay the Spire (pas de déplacement).

- 10 PD par tour au départ, augmentés par paliers de niveau du personnage, et modifiables par l'équipement, les cartes, les compétences, la fatigue et le moral.
- PD non dépensés : perdus à la fin du tour, sauf compétence spéciale ou entraînement.
- **Déplacement (refait le 28/12/2026, demandé par l'auteur après sa première partie)** : il ne coûte plus de PD. Chacun, héros ou monstre,
  a **3 pas par tour** au départ, comme dans Dofus ; équipement, compétences, terrain et statuts les changent. On n'est plus au contact dès le premier tour.

Exemples de coûts :

| Carte | Source | Coût | Effet |
|---|---|---|---|
| Coup droit | Épée | 4 PD | Dégâts faibles, corps à corps |
| Coup préparé | Épée | 5 PD (le reste des PD sert encore) | Un seul à la fois. Refait le 29/12/2026 à la demande de l'auteur : il ne vise plus personne et ne frappe plus dans le vide. Il reste prêt, d'un tour à l'autre, et tombe sur le premier ennemi qui vient au contact, ou avant le coup de celui qui y est déjà. Les bêtes ne le devinent pas. Même règle pour la hache (6 PD) et la lance (6 PD, 3 cases). |
| Parade | Bouclier | à définir | Réduit ou annule la prochaine attaque reçue |
| Crachat (statut) | Slime | 2 PD pour la retirer | Déplacement 2× plus cher tant qu'elle est en main |
| Épuisement (statut) | Fatigue forte | à définir | Occupe une place en main |
| Fuite | Toujours disponible, sur une case de sortie | à définir, termine le tour | Voir §8.2 |

Équilibrage à surveiller : le déplacement est bon marché, donc fuir et attaquer à distance pourrait dominer. Réglable par les données.

### 7.5 Portée, hauteur et ligne de vue

- Chaque carte a une portée de base (ex. épée : 1 case ; arc : 2 à 4 cases).
- La portée est modifiée par la hauteur : le surplomb augmente la portée des attaques à distance (ex. +1 case par niveau de hauteur) ; tirer vers le haut la réduit.
- Le surplomb donne aussi un léger bonus de dégâts ou de précision.
- Ligne de vue : les obstacles (rochers, arbres, falaises) bloquent les attaques à distance.
- L'IA des monstres utilise les mêmes règles.

### 7.6 Emplacements d'équipement à gemmes (abandonné ; la tenue du héros est en §7.13)

Remplacé par les cartes de compétence rares. Pourrait revenir plus tard sous une autre forme (gemmes, runes, artisanat).

### 7.7 Questions ouvertes sur les cartes

- Évolution : choix définitif, ou la carte d'origine reste disponible ?
- Bouclier : quelles 3 cartes de l'arme sont remplacées (fixé ou au choix) ?
- Plusieurs exemplaires d'une même carte autorisés dans le deck ?
- Les cartes de compétence rares sont-elles échangeables entre les deux joueurs ?
- Une carte de compétence rare a-t-elle besoin d'un type d'arme pour être jouée ?
- Campement : comment l'établit-on exactement (objet, kit, compétence) ?

### 7.8 Fatigue (décidé)

- Barre de fatigue qui diminue avec les actions physiques : combats (cartes jouées, déplacements en combat), longs trajets, récolte, artisanat physique, fuites.
- Elle ne se recharge qu'en se reposant en lieu sûr (ville, village, auberge, campement). Le campement récupère moins bien que l'auberge.
- **Adoucie le 28/12/2026 (demandé par l'auteur : le héros s'enlisait)** : fatigué sous 40 (−1 PD, 8 % plus lent), très fatigué sous 15. Un combat coûte 2, une carte 1, quatre pas 1 ; vingt dalles de marche, 1.
- Buts : empêcher le farm intensif d'XP, rendre chaque engagement réfléchi, donner du sens aux retours en ville et au campement.
- **Effets progressifs (décidé)** :
  - Fatigue légère : aucun effet.
  - Fatigue moyenne : PD max réduits (ex. −1 ou −2), déplacement en exploration plus lent.
  - Fatigue forte : des cartes de statut Épuisement sont ajoutées au deck au début de chaque combat (elles prennent de la place dans la main).
  - Épuisement total : impossible d'engager un combat volontairement ; seulement fuir ou se défendre si on est attaqué.
- **Nuances (décidé)** :
  - Nourriture et consommables récupèrent un peu de fatigue (lien avec la récolte et la cuisine).
  - Une compétence d'Endurance ou un entraînement ralentit la fatigue (spécialisation).
- À décider : les actions magiques consomment-elles la même barre ou une autre ressource ?
- Premier prototype, remplacé (`Data/fatigue_rules.tres` fait foi) : endurance sur 100 ; fatigue moyenne sous 60 (−2 PD, marche 25 % plus lente) ; forte sous 30 (2 cartes Épuisement, 2 PD pour s'en débarrasser) ; épuisement à 0 (le monstre attaque toujours avec l'initiative). Coûts : 3 par combat, 2 par carte jouée, 1 pour 2 pas en combat, 8 pour une fuite, 1 pour 8 cases en exploration. Le repos au campement remonte à 80 au plus.

### 7.9 Moral (décidé)

- Le moral dépend de l'écart de niveau entre les combattants : le plus fort est boosté globalement, le plus faible pénalisé. Il s'applique au joueur comme aux monstres.
- Exemple : un joueur niveau 10 contre un slime niveau 1 frappe plus fort, a plus de PD ou un déplacement moins cher, peut rejoindre le monstre très vite et le tuer en un coup. Inversement, un joueur niveau 3 face à un loup niveau 8 est affaibli.
- Effets : bonus ou malus sur les dégâts, les PD, le coût du déplacement, la portée.
- **Plafond (décidé)** : l'effet est limité (ordre de grandeur ±30 %), pour qu'un joueur habile puisse battre un monstre plus fort que lui. Combiné au bonus d'XP contre les monstres forts, ça récompense la prise de risque au lieu de l'interdire.
- **Moral dynamique en combat (décidé)** : il évolue pendant le combat (chef de meute tué → moral de la meute qui chute ; allié tombé ; PV bas ; coup critique). L'IA s'en sert : un monstre au moral effondré tente de fuir.
- **Effet sur le monde (décidé)** : en exploration, un monstre au moral très bas évite le joueur (un slime niveau 1 fuit un joueur niveau 10).
- **Pas de victoire automatique (décidé)** : même avec un écart énorme, le combat se joue. Sinon, on farmerait trop vite les monstres et le butin de bas niveau, et donc les quêtes de bas niveau de la guilde. Le moral rend ces combats rapides, la faible XP et la fatigue les rendent peu rentables.

### 7.10 Déroulement du tour : file d'actions, fantôme et validation (décidé le 16/12/2026)

**Changé le 28/12/2026 (demandé par l'auteur) : marcher se fait tout de suite.** Un clic sur une case bleue, et le héros y va. C'est la seule
action directe ; les cartes attendent toujours dans la file. Si les cartes prévues ne portaient plus
de là-bas, elles se jouent d'abord, puis le héros marche : la case le dit au survol. Un pas ne se reprend pas.

**Changé le 30/12/2026 (demandé par l'auteur, réalisé) :**

- **Gâcher est permis** : on peut viser une bête que la file aura déjà tuée. Le coup part dans le vide et ses points sont perdus ; à lui de compter.
- **La Parade se prépare** : le héros se met en garde, et elle ne sert que si on l'attaque avant son prochain tour. Sa posture se voit ; celle du coup préparé l'emporte si les deux attendent.
- **Qui mène donne les ordres** : le joueur ne commande que le groupe qu'il a formé. Venu aider des aventuriers, il voit ce que leur chef décide (« Tous sur… ») et en fait ce qu'il veut.
- La flèche de visée sort de la carte et finit sur la cible, cerclée : rouge si elle est à portée, éteinte sinon.

Le tour ne s'exécute plus action par action : le joueur **compose** son tour, puis le **valide**.

- Chaque action (déplacement, carte) s'ajoute à une **file**, affichée dans une barre en bas de l'écran avec le coût en PD cumulé. On peut retirer ou réordonner une action tant que le tour n'est pas validé.
- **Fantôme** : le déplacement prévu montre un héros fantôme à sa case d'arrivée. Les actions suivantes partent de cette position.
- **Aperçu exact** : la simulation étant pure, le jeu calcule le résultat de la file sur une copie du combat : PV restants des cibles, bloc, case d'arrivée.
  - Le hasard reste caché : la pioche, et les réactions ennemies qui ne sont pas encore annoncées.
  - Les intentions ennemies déjà affichées (§9) restent visibles comme aujourd'hui.
- **Validation** (Espace ou bouton) : la file se joue, avec animations, effets (§4.1) et réactions en temps réel (§7.11).
- En haut de l'écran, une **barre d'initiative** montre l'ordre des tours (héros, alliés, monstres), comme dans Dofus. Ce n'est pas la même barre que la file d'actions.
- Le sablier de 30 s (§12) s'applique à la composition du tour. La résolution ne consomme pas de temps.
- **Choix de réalisation (16/12/2026, à valider)** :
  - « Valider le tour » (Espace ou bouton) joue la file **puis termine le tour** : rien de ce qui se passe pendant le tour du héros ne dépend du hasard (la pioche n'a lieu qu'au début d'un tour), donc l'aperçu suffit et un second bouton « fin du tour » serait inutile. Les PD non dépensés sont perdus comme avant (sauf « Réserve »).
  - Sablier vide : la file déjà composée est jouée, puis le tour passe.
  - Retirer une action : clic sur sa tuile dans la file, ou clic droit (la dernière). Les actions qui en dépendaient (cible plus à portée sans le déplacement retiré) tombent avec elle ; les coûts suivants sont recalculés.
  - **Changer l'ordre (réalisé le 25/12/2026)** : on glisse une tuile à sa nouvelle place (un trait doré la montre), ou Maj + son numéro pour l'avancer d'un cran. Tout ou rien : si une action ne pouvait plus se jouer, la file reste comme elle était et la consigne dit laquelle. L'ordre compte : il peut créer un enchaînement.
  - La fuite s'ajoute aussi à la file (bouton Fuir quand le fantôme est sur une case de sortie).
  - Aperçu : PV « avant → après » au-dessus des têtes et dans la liste des ennemis, « VAINCU » si la file l'abat ; au survol d'une cible avec une carte choisie, le résultat exact de cette carte.
  - Barre d'initiative : vignettes (portrait ou initiale) dans l'ordre de jeu à partir du combattant actif, cadre bleu pour le camp du joueur, rouge pour l'ennemi, petite jauge de PV.

### 7.11 Réactions en temps réel, inspiration Clair Obscur (décidé le 16/12/2026)

**Seulement en garde (31/12/2026, l'auteur trouvait les parades trop fréquentes).** L'anneau ne s'ouvre que si le héros a joué une carte de garde
à son tour (Parade, Bouclier levé…). La garde tient jusqu'à son prochain tour. Sans elle, le coup porte, sans rien demander.

**Refait le 28/12/2026 (demandé par l'auteur : trop facile, et rien ne l'annonçait).**

- **Une annonce d'abord** : la touche bat, un trait fin part de l'attaquant. L'anneau ne se resserre qu'ensuite (0,6 s).
- **Tout petit (29/12/2026, l'auteur la trouvait trop imposante)** : un hexagone au-dessus de la tête, sans voile, sans bandeau et sans consigne. Le mot (« Pare ») disparaît avec l'habitude.
- **Plus serré** : ±0,09 s pour parer, ±0,028 s pour le geste parfait, ±0,05 s pour esquiver. L'anneau n'a plus toujours la même durée : on lit le coup, on ne compte plus.
- **L'expertise d'arme remplace l'option « parade facile »** : chaque carte d'une famille d'armes au niveau 3 ou plus élargit la marge de 9 %, jusqu'à huit
  cartes. Cinq rangs : débutant, puis initié, aguerri, expert et maître à 1, 3, 5 et 8 cartes (`WeaponExpertise`). Elle se lit dans le sac, sur l'arme.
- Il reste « parade automatique » (toujours simple, jamais parfaite), pour qui ne peut pas jouer de réflexes.

But : ne jamais rester spectateur. Le vrai défaut de Dofus, c'est d'attendre pendant le tour de l'ennemi.

- **Défense (décidé)** : pendant les attaques ennemies, une fenêtre de **parade** ou d'**esquive** s'ouvre au moment de l'impact (un anneau qui se resserre sur une bande dorée fixe, un seul appui).
  - Réussie : dégâts réduits.
  - Parfaite : dégâts annulés, et petite contre-attaque.
  - Ratée : dégâts normaux, sans autre punition.
  - Les monstres annoncent leurs attaques avec un geste lisible : le rythme de leur animation se lit et s'apprend.
- **Enchaînements offensifs** : certaines suites de cartes dans la file déclenchent un QTE qui offre un coup gratuit. Exemple : Coup droit puis Revers de la lame → « Taille finale ».
  - Un raté ne fait perdre que le bonus, jamais l'action déjà validée.
  - Les enchaînements sont des **données** (`.tres`) : une suite de cartes ou de familles, la fenêtre de temps, le coup offert. L'auteur peut en créer sans code.
  - Les QTE restent **rares et courts**, pour ne pas devenir une corvée.
  - **Déblocage, validé le 16/12/2026** :
    - un enchaînement de base par arme, disponible dès le départ, pour apprendre la mécanique ;
    - les autres se débloquent par l'XP des cartes (ex. niveau 3 de Revers) ou par une branche d'évolution (§7.2), ce qui donne du sens à la progression ;
    - quelques enchaînements cachés se découvrent en jouant, comme Estoc plongeant.
- **Accessibilité** : option « parade automatique » (réussite simple assurée, jamais parfaite).
- **Défense : choix de réalisation (16/12/2026, à valider)** :
  - Espace ou F : parer.
  - **Esquive (25/12/2026, validée par l'auteur, réalisée)** : Maj, pendant le même anneau, entre les deux traits bleus (±0,09 s, deux fois plus serré que la parade). Réussie : la carte entière part dans le vide, statuts et recul compris, et le héros saute sur une case libre. Ratée : la moitié de dégâts en plus. Impossible les pieds pris (toile, crachat), sans case libre, ou contre un coup de zone. Les « réactions automatiques » parent toujours, elles n'esquivent pas.
  - **Refait le 24/12/2026 (demandé par l'auteur : trop fin, trop rapide, on ne comprenait pas quoi faire)**. Un éclat doré annonce le geste. Une large **bande dorée** reste fixe ; un **anneau bleu** se resserre à vitesse constante pendant 1,15 s. On appuie quand il est dans la bande ; son cœur clair donne le geste parfait. La touche est écrite au centre, la consigne dessous. Réussi : une onde et des étincelles.
  - **La bande dit la vérité** : sa largeur est exactement la tolérance (±0,18 s parade, ±0,06 s parfaite, doublées avec « fenêtres larges »). Elle s'élargit ou s'amincit selon la **difficulté** : un adversaire de plus haut niveau frappe plus sec, une carte chère se voit venir, un long enchaînement est plus serré (`ReactionEase`, de 0,65 à 1,5). Appuyer trop tôt est définitif : on ne peut pas marteler.
  - Parade : moitié des dégâts. Parfaite : aucun dégât et riposte de 2. Tout est réglable dans `Data/combat_rules.tres` (groupe « Réactions »).
  - Ne se parent pas : les charges (le déplacement s'anime avant le coup) et les coups préparés (annoncés un tour à l'avance : la carte Parade y répond).
  - Pendant le tour des autres, la main s'abaisse pour dégager le terrain.
- **Enchaînements : choix de réalisation (16/12/2026, à valider)** :
  - Une suite = des cartes jouées d'affilée **sur la même cible**. Les cartes sur soi (Parade, Bouclier levé) entrent dans la suite ; les déplacements ne la cassent pas ; une carte sur une autre cible la fait repartir de zéro ; la fin du tour l'efface. Une carte ne sert qu'à un enchaînement.
  - La file d'actions marque la carte qui termine un enchaînement : cadre doré et « + NOM DU COUP ». L'aperçu ne compte pas le bonus, puisqu'il dépend du QTE.
  - À la validation, la file se joue action par action. Après la carte qui termine l'enchaînement, l'anneau de la parade se resserre sur **la cible** pendant que le héros frappe le coup offert : même touche (Espace ou F), mêmes fenêtres, mêmes options d'accessibilité.
  - Réussi : dégâts du coup offert. Parfait : dégâts plus forts, et le coup frappe comme un coup lourd (secousse, arrêt sur image). Raté : rien de plus, l'action déjà jouée reste.
  - Les enchaînements se rangent dans l'arme qui les donne (`Data/Combos/*.tres`, champ « Combos » de l'arme) : on ne les connaît que l'arme en main.
  - Premiers enchaînements :
    - Épée : **Garde et riposte** (Parade → Coup droit, de base, jouable avec le deck de départ) ; **Taille finale** (Coup droit → Revers, niveau 2 du Coup droit) ; **Fente croisée** (Fente → Estoc, niveau 3 du Revers) ; **Chute du faucon**, caché (Estoc plongeant → Coup droit, débloqué avec la branche d'évolution).
    - Arc : **Doublé** (Tir rapide → Tir). Bouclier : **Contre-choc** (Bouclier levé → Coup de bouclier).
  - Un enchaînement caché ne s'affiche pas dans la file. Quand on le déclenche, il s'annonce « ENCHAÎNEMENT ? » ; réussi une première fois, il est découvert : il est sauvegardé et s'affiche ensuite.
- **Multijoueur** : chaque QTE se joue sur la machine du joueur concerné, qui n'envoie que le résultat (pas de souci de latence).

### 7.11 bis Le coup appuyé (28/12/2026, demandé par l'auteur, réalisé)

**Seulement sur une ouverture (31/12/2026, l'auteur le trouvait trop fréquent).** Un coup normal ne demande plus rien. L'anneau vient après une parade ou
une esquive réussie, jusqu'à la fin du tour qui suit, ou contre une cible ébranlée. Les enchaînements, connus ou non, gardent le leur.

- Sur la **dernière attaque du tour**, un anneau se referme : appuyer au bon moment ajoute 30 % de dégâts, 60 % si c'est parfait. Rater ne coûte rien. Une fois par tour, pour que cela reste un plaisir et non une corvée.

### 7.11 ter Garde ou coup préparé, à chaque tour (31/12/2026, demandé par l'auteur, réalisé)

- Chaque arme a **deux postures**, toujours à portée : une garde et un coup préparé. Elles ne se piochent pas, ne prennent pas de
  place dans le deck, et se prennent une fois par tour. Se protéger ou punir devient un choix, jamais un tirage.
- Chaque arme a les siennes : la hache repousse, la dague rend le coup, le bâton tient à distance…
- **Les ennemis armés font pareil**, et leur intention l'annonce : on n'attaque pas de face celui qui attend.

### 7.12 Lisibilité des cartes et de la progression (décidé le 16/12/2026)

- **Main vivante**, à la Slay the Spire :
  - cartes en éventail ;
  - la carte survolée grossit, se soulève et écarte ses voisines ;
  - on glisse la carte vers sa cible, avec une flèche courbe ;
  - la carte jouée s'envole vers la file d'actions ;
  - une carte trop chère est grisée et tremble si on insiste.
- **XP visible partout** : une jauge d'XP sur chaque carte (main, deck, collection). En fin de combat, gain animé : « +12 XP », la jauge se remplit, éclat à la montée de niveau.
- **Écran Deck** (touche dédiée) : consultable partout, en lecture seule hors du feu de camp. La règle « on compose son deck au feu de camp » (§7.1) ne change pas, mais on voit toujours ses cartes, leur niveau et leurs évolutions.
- Le feu de camp, où l'on compose le deck, doit être plus visible et expliqué : l'auteur ne l'avait pas trouvé.

### 7.13 Tenue, ceinture et consommables (23/12/2026, demandé par l'auteur)

- **Neuf emplacements de tenue** : chapeau, collier, deux boucles d'oreilles, plastron, gants, ceinture, pantalon, chaussures, en plus des armes. Bonus possibles : PV, armure (dégâts reçus en moins), dégâts, PD, vitesse de marche, utilitaires.
- **Un consommable est une carte de ceinture** : potion, bandage, cataplasme, antidote, fiole acide. Elle s'ajoute à la main sans compter dans sa limite, coûte des PD, et chaque exemplaire joué quitte le sac, même en cas de défaite. Une seule fois par combat et par emplacement.
- **La ceinture fixe leur nombre** : 1 avec la ceinture de recrue, plus avec les suivantes. C'est le frein qui garde les combats tendus.
- **Fenêtre du sac** (touche I) : le héros en pied entouré de sa tenue, la ceinture dessous, le sac en icônes ; une case choisie montre son détail et ses actions.
- **La tenue s'use** aux coups reçus et se répare (§7.18).
- **Épée usée** au départ (−1 dégât), l'épée d'entraînement (−2) reste à la formation, l'épée courte s'achète, l'épée d'acier (+1) se forge.

### 7.14 Le terrain comme arme (25/12/2026, demandé par l'auteur, réalisé)

- **Pousser** : certaines cartes font reculer la cible tout droit (coup de bouclier, balayage, coup de pied, charge à la hache, bois de l'arc ; ruade, ogre, géant, golem, dragon chez les monstres). Contre un arbre, un rocher, une souche ou le flanc d'une butte : choc. Contre un combattant : choc pour les deux, alliés compris. Du haut d'une butte : chute, par niveau. À l'eau : −2 PD au tour suivant. Les grosses bêtes (golem, ogre, dragon, ours…) ne reculent pas. Une parade parfaite annule le recul.
- **Le feu** : l'herbe s'embrase sous la cible (boule de feu, crachats et souffles). Une case en feu brûle qui y entre et qui y commence son tour. À chaque tour de table, le feu avance d'une case dans le sens du vent, et saute aux arbres, souches et toiles voisins. Il dure 2 tours et ne reprend jamais sur la cendre : un incendie s'éteint toujours.
- **Le givre** : gèle le sol et l'eau autour de la cible pendant 3 tours. L'eau gelée se traverse ; qui est poussé sur la glace glisse jusqu'au bout. La glace éteint le feu.
- **Les toiles** : y entrer coûte 3 pas (sauf aux araignées), une poussée s'y arrête, et elles brûlent d'un rien.
- **Dégâts** : 3 PV pour un choc ou une chute, 2 pour le feu, ou 8 % et 5 % des PV max si c'est plus : le décor compte encore contre les grosses bêtes. Ni armure, ni parade, ni moral. Réglages dans `Data/combat_rules.tres`.
- **Le courant (27/12/2026, réalisé)** : la foudre court dans l'eau que touche la cible, jusqu'à 4 cases, et blesse tous ceux qui touchent la même, alliés compris ; seul le lanceur est épargné. Sous la pluie, elle passe aux voisins. Ni armure ni parade n'y changent rien. Le héros a sa carte, Éclair, à deux versions.
- **Les rochers (27/12/2026, réalisé)** : 3 PD pour renverser un rocher voisin. Il roule tout droit sur 3 cases au plus, écrase le premier venu (deux chocs), se brise ou coule, et sa case se libère.
- **Ronces et ambre (27/12/2026, réalisé)** : les bêtes de région en couvrent le sol. On s'y empêtre comme dans une toile ; les ronces brûlent, l'ambre non.
- **La hauteur** : portée et dégâts en plus depuis une butte (§7.5) ; c'est maintenant écrit en montrant la case.
- **Aucun hasard, tout se lit d'avance** : silhouette orange là où finira l'ennemi repoussé, cases orange que le feu va gagner, PV exacts dans la file.
- Sous terre, ni vent ni herbe : seuls le bois et les toiles brûlent.

**Accélérer (26/12/2026, validé par l'auteur, réalisé)** : garder V appuyée fait défiler les actions des autres, jamais les siennes ni les parades. Un appui bref
règle toujours la vitesse générale. Passer un combat trop facile a été refusé par l'auteur.

### 7.15 Confort de lecture (26/12/2026, validé par l'auteur, réalisé)

- Page « Confort de lecture » des options : taille des textes de 100 à 130 %, couleurs corrigées pour trois formes de
  daltonisme, tremblements de l'écran désactivables.
- Une fenêtre trop grande pour l'écran se réduit d'elle-même.

### 7.16 Boussole (26/12/2026, demandé par l'auteur, réalisé)

- Une rose des vents déroulée en barre, en haut de l'écran : ce qui est au milieu est droit devant.
- En bleu, le camp, les villages connus et les donjons proches ; en or, les buts (quêtes suivies, histoires, épreuve, chasse).
  Le nom et la distance s'écrivent quand on regarde vers le repère. Un but hors du champ reste au bord, du côté où tourner.
- Discrète : ni cadre ni fond, petite et à demi transparente. Rien que la carte ne sache déjà. Absente en combat et sous un toit ; sous terre, elle ne montre que la sortie. Se coupe dans « Confort de lecture ».

### 7.16 bis Quête suivie (28/12/2026, refait le 30/12/2026, demandé par l'auteur, réalisé)

- **Une seule à la fois**, choisie dans le carnet (J) : son but en quelques mots sous le cadre du héros, le compte en hexagones. Ni cadre ni fenêtre.
- Elle a son repère dans le monde et sur la boussole : la bête la plus proche, le lieu, ou la personne à qui la rendre.
- De toutes sortes : guilde, villages à relever, services. Règles : `QuestTracking`.

### 7.17 Cadre du héros replié (26/12/2026, demandé par l'auteur, réalisé)

- Replié par défaut : le portrait et des jauges graduées, sans texte, même en combat. Rouge : vie ; vert : endurance (elle
  vire à l'orange puis au rouge avec la fatigue) ; bleu : points de décision, en combat ; violet : mana, une fois éveillé.
  Les chiffres s'écrivent au survol.
- Sa flèche (ou P, ou la croix à droite) ouvre le détail : nom, chiffres, XP, bourse, rang, quêtes, météo, repas, effets en
  combat. Le choix est retenu.

### 7.18 Seconde arme, armes de fortune et usure (26/12/2026, demandé par l'auteur, réalisé)

But : ne pas s'ennuyer au début avec trois cartes, et pouvoir changer de façon de jouer sans menu.

- **Une seconde arme dans le dos**, visible sur le personnage. Une touche (R, ou le stick gauche) l'échange avec celle qu'on
  tient, partout et en plein combat. Au début, cela fait 3 + 3 cartes.
- **En combat** : 2 PD, une fois par tour, dans la file d'actions comme le reste. La prochaine attaque du tour gagne
  2 dégâts (l'élan). Les cartes de statut suivent le combattant, pas l'arme. L'enchaînement en cours est perdu.
- **Un deck par équipement** : l'épée, l'arc, l'épée et le bouclier ont chacun le leur. Composer un deck demande toujours
  un lieu sûr ; en changer, non.
- **Armes de fortune**, sans atelier ni maître, avec du bois mort, de la fibre et une pierre : arc dégrossi, bâton noueux,
  couteau de silex, écu d'écorce. Elles frappent presque comme les vraies mais s'usent cinq fois plus vite.
- **Armes amochées** ramassées sur les maraudeurs, bandits et gobelins : dague rouillée, hache ébréchée, arc rapiécé,
  bouclier cabossé. Le jeu donne d'abord ce qu'on n'a pas ; un double remet à moitié en état celle qu'on possède.
- **Usure** : un point par carte jouée avec l'arme, un point à une pièce de tenue par coup reçu. Sous un quart : −1 dégât.
  À zéro : −2 dégâts, ou une tenue qui protège à moitié. **Rien ne casse jamais.** La jauge n'apparaît que sur ce qui a servi.
- **Réparer** : Garrun et Ferrand remettent à neuf contre des pièces (environ 12 % du prix d'achat) ; Garin, le père, sait
  remonter jusqu'à la moitié ; la trousse d'entretien rend un tiers, n'importe où.
- **À portée de main** : chaque combat met une carte trouvée sur place à côté de la ceinture, à usage unique : pierre,
  branche morte ou poignée de sable selon le terrain. Elle ne dépend pas de l'arme tenue.
- **Améliorer une arme de fortune** : à force de jouer ses cartes, on sait quoi y changer. Avec quelques matériaux, elle passe
  deux étapes depuis le sac, sans atelier : arc dégrossi → arc raidi → arc de frêne ; couteau de silex → silex emmanché →
  couteau de veneur ; bâton noueux → bâton lesté → bâton du marcheur ; écu d'écorce → écu de peau → écu du voyageur.
  La dernière étape vaut un peu mieux que l'arme du marchand : c'est la récompense de qui garde la sienne.
- Règles : `WeaponSet`, `Upkeep`, `Loadout` ; prix et chances dans `Data/`.

### 7.18 bis Apprendre une arme, et la sortir (30/12/2026, demandé par l'auteur, réalisé)

- **Les cartes d'une arme viennent une par une** : deux en la prenant (de quoi frapper, de quoi se protéger), les autres après 4, 10,
  18 puis 28 cartes de ce type jouées, une par combat au plus. L'épée du départ et les armes prêtées par Hilda sont complètes, un
  bouclier ou un grimoire aussi ; ce qu'on savait déjà n'est pas repris. Mesuré : à deux cartes, un combat dure un tour de plus.
- **Sortir une arme fait un geste, une fois par combat** : épée, +3 de parade ; hache, repousse d'une case ; arc, un bond en arrière ;
  lance, −1 PD au plus proche ; dague, +2 pas ; bâton, écarte la prochaine carte de statut. Jamais de dégâts, et un geste qui ne
  servirait à rien reste disponible.
- Règles : `WeaponLessons`, `Flourish`.

### 7.19 Pièces rares (26/12/2026, validé par l'auteur, réalisé)

Huit pièces de tenue qui changent la façon de jouer plutôt que d'ajouter des chiffres.

| Pièce | Effet |
|---|---|
| Bottes du messager | Après 3 cases parcourues dans le tour, les attaques font 3 dégâts de plus |
| Ceinture à deux boucles | La première attaque après un changement d'arme coûte 2 PD de moins |
| Gilet du veilleur | En fin de tour, chaque PD gardé donne 2 de parade (3 PD au plus) |
| Collier de rancunes | 2 dégâts de plus par carte de statut en main |
| Gants d'épines | Qui frappe au contact prend 2 dégâts |
| Chapeau d'affût | Après un tour sans attaquer, la première attaque fait 5 dégâts de plus |
| Boucle sangsue | 1 PD de plus par tour, contre 2 PV |
| Braies de poursuite | Abattre un ennemi rend 3 cases de déplacement |

- Quatre attendent chacune au fond d'un donjon, la première fois. Les autres se trouvent dans les coffres à l'écart ; jamais en double.
- Effets dans `Perks`, nature de la pièce dans `GearKnack`. Mesure : `--balance=rare`.

### 7.19 bis Ensembles et équipement par niveau (28/12/2026, demandé par l'auteur, réalisé)

| Ensemble | Niveau | 3 pièces | 5 pièces |
|---|---|---|---|
| Cuir | 1 | 4 PV | Abattre un ennemi offre 1 pas de plus |
| Fer | 7 | 1 d'armure | Qui frappe au contact perd 3 PV |
| Ombre | 10 | 8 % de vitesse | Après une course dans le tour, les attaques font 3 dégâts de plus |
| Chitine | 14 | 10 PV | On n'est plus repoussé ; finir un tour sans bouger rend 4 PV |
| Givre | 18 | 12 PV, 1 d'armure | Après un tour sans attaquer, la première attaque fait 7 dégâts de plus |
| Maudit | 24 | 10 PV, 1 dégât | Chaque carte de statut en main ajoute 3 dégâts |
| Dragon | 32 | 20 PV, 1 dégât | La première attaque du tour envoie 8 dégâts de foudre aux voisins de la cible |

- Chaque ensemble : cinq pièces, chacune avec son modèle sur le héros. On les fabrique ou on les trouve ; il faut le niveau pour les porter. Données dans `Data/Sets/`.
- **Armes** : chaque famille a ses versions aux mêmes paliers.
- **Miniatures** : l'objet 3D du jeu, photographié en studio (`Tools/blender/studio_miniatures.py`), jamais une image générée.

### 7.20 Journal de partie (26/12/2026, validé par l'auteur, réalisé)

Pour régler le rythme sur une vraie partie plutôt que sur des combats joués par l'ordinateur.

- Le jeu note le temps passé devant l'écran à chaque étape, les combats (issue, durée, PV perdus), les cartes jouées et celles
  qu'on emporte sans jamais les jouer, les niveaux, les donjons et les détours.
- **Rien n'est envoyé.** Un fichier par héros, sur l'ordinateur ; ni nom de héros, ni nom d'ami dedans. Il se coupe dans les options.
- Un résumé lisible (`.txt`), et la même chose ligne à ligne. Règles dans `PlayJournal`.

## 8. Engagement, terrain de combat et fuite

### 8.1 Engagement et terrain (décidé)

- **Deux échelles (décidé)** : en exploration, le monde est fait de très grandes dalles hexagonales (impression de grandeur, à la manière des cartes d'exploration de certains JRPG). Quand un monstre engage le combat (ou que le joueur l'attaque), le combat est instancié sur une carte à part en petites cases, générée à partir de la grande dalle où se trouve le joueur.
- Pas de map générique : le décor de la carte de combat vient de la dalle. Une dalle de forêt donne beaucoup d'arbres qui coupent la ligne de vue et le passage ; une prairie, presque rien ; une colline, des reliefs. Le bord de la carte reprend les dalles voisines (lisière de forêt, rive d'un lac).
- Le motif du terrain dépend donc du lieu : forêt dense, falaise, gué, ruines…
- **Agrandie le 28/12/2026 (demandé par l'auteur)** : la carte de combat est plus vaste, on part plus loin les uns des autres. Attaqué par surprise, on choisit quand même sa case de départ ; l'adversaire joue le premier.
- Prototype : dalles d'exploration de 10 m (petites cases de 2 m en combat), zone de combat de rayon 5 entourée d'une couronne de décor voilée ; les combattants partent face à face, dans la direction où le monstre se trouvait, plus écartés s'il venait de loin.
- **Chaque endroit a son terrain (25/12/2026, demandé par l'auteur, réalisé)** : plaine, forêt, rochers, colline, rive, route, ruines, grotte, salle bâtie (`ArenaPlace`). La taille change (rayon 4 à 7), plus grande quand on est nombreux. Obstacles du lieu : pans de mur et caisses dans les ruines, caisses renversées sur la route, stalagmites en grotte. Départs tirés au sort mais logiques : chacun arrive de son côté, une bête surprise peut être de flanc. On vérifie toujours que tout le monde peut se rejoindre et fuir.
- Positions de départ variables, selon la direction d'où vient chacun au moment du contact.
- Attirer un monstre (aggro) vers un endroit favorable (hauteur, goulet, obstacle, proximité d'une sortie) et choisir son angle d'approche.
- Réciproque : un monstre qui tend une embuscade choisit lui-même le terrain et l'orientation. La discrétion et la perception prennent tout leur sens.
- Points techniques :
  - Le serveur détermine qui a l'initiative (qui a repéré l'autre en premier).
  - La carte de combat est générée à partir des données de la dalle, donc rien à créer en plus côté assets.
  - Les monstres proches peuvent rejoindre le combat (appel à l'aide). Prototype : ceux qui sont sur une dalle voisine du déclencheur ou du joueur (une meute chasse ensemble).

- **Face à un débutant, toute la bande ne vient pas (26/12/2026, mesuré)** : jusqu'au niveau 4, deux à trois ennemis entrent dans
  le combat selon leur niveau ; les autres hésitent et s'éloignent un moment. Seul contre quatre gobelins, on perdait toujours. `Muster`.

- **Hors du terrain** (30/12/2026, demandé par l'auteur) : ni rocher, ni caisse, ni souche, seulement quelques arbres à deux cases du bord,
  et tout se fond dans la nuit en s'éloignant. Ce qui se voit clairement sert au combat.
  Au loin, le pays se devine en silhouettes (arbres ou collines) ; les cases d'herbe prennent la couleur du lieu, l'herbe pousse à leur bord.

### 8.1 bis Ce qui traîne sur le terrain (29/12/2026, demandé par l'auteur, réalisé)

- Pierres, branches et sable ne sont plus donnés : une chose traîne parfois (moins d'un combat sur deux depuis le 30/12/2026, à la
  demande de l'auteur), à 2 ou 4 cases du héros, sur une case dorée. **Passer sur la case suffit pour ramasser**, sans PD : c'est le détour qui se paie. La carte reste en main
  jusqu'à ce qu'elle serve, ou jusqu'à la fin du combat.
- Une compétence en ajoute une ; à deux, il y en a une de plus, et le premier arrivé la prend. Les monstres n'y touchent pas.
- Règles : `CombatSession.Litter`. Données : `Finds` du catalogue (carte, modèle, terrains).

### 8.1 ter La tenaille et les rôles (29/12/2026, demandé par l'auteur, réalisé)

- **Tenaille** : frapper au contact une bête coincée entre soi et un allié fait +2. Seul, un arbre, un rocher ou un mur derrière elle compte aussi (ajout de Claude, pour que la règle serve en solo). La même chose vaut contre le héros.
- **Rôles** : le gobelin sorcier et le liche soignent les leurs. Hobgobelin, fourmi soldat, chevalier déchu et golem prennent le premier coup de chaque tour porté à un voisin (« COUVERT » s'affiche au-dessus de lui).
- **Chapardeurs** : gobelins et bandits ramassent ce qui traîne et s'en servent. Tués avec, ils le laissent tomber.
- **Une seule pierre en poche** : un gobelin de mêlée ne lance la sienne qu'une fois par combat, puis il vient au contact ou va en ramasser une.

### 8.1 quater L'œil du métier (30/12/2026, demandé par l'auteur, réalisé)

- À partir du **niveau 3 d'un métier**, deux combats sur trois, si le terrain s'y prête, une case dorée de plus. Une seule à la fois, et
  elle remplace ce qui traîne : le terrain ne doit pas se remplir.
- **Mineur** : de cette case, le rocher voisin roule plus loin et frappe plus fort (3 fois un choc au lieu de 2). **Bûcheron** : l'arbre
  voisin s'abat sur trois cases, tout le monde dessous est touché, alliés compris, et la vue se dégage. Même prix : 3 PD.
- **Herboriste** : une plante à cueillir en passant, l'ayapana mâchée (2 PD, 5 PV et un statut en moins).
- Règles : `CombatSession.TradeSpots`. Données : `TradeFinds` du catalogue.

### 8.1 quinquies Ne jamais chercher l'ennemi (31/12/2026, demandé par l'auteur, réalisé)

- **Un ennemi tombe** : si aucun autre n'est à l'écran, la vue glisse vers le plus proche en gardant le héros ; sinon il luit, sans bouger la caméra.
- **Hors de l'écran** : son portrait au bord, une flèche, et la distance en cases (`ScreenEdge`, `FoeMarks`). Dans le noir, seuls ceux qu'on a vus y sont.
- **Un clic** sur ce portrait, ou sur sa ligne dans la liste des ennemis, le montre. Au début de chaque tour, le héros et un ennemi au moins se voient.

### 8.2 Fuite (décidé)

- On ne peut fuir que depuis une case de sortie :
  - les cases du bord de la map de combat, signalées par un bord clair (le rouge est réservé au danger, §5.2) ;
  - ou des sorties particulières du terrain (entrée de grotte, pont, passage).
- **Fuir coûte 5 PD** (29/12/2026, choix de l'auteur ; `CombatSession.FleeCost`), la moitié d'un tour : il reste de quoi poser une parade, avant ou après. Le bouton FUIR, doré comme le bord, n'apparaît sous « Valider le tour » que sur une case de sortie ; un second appui y renonce. Quitter la case annule la fuite. Un monstre, lui, y passe son tour entier.
- Validation : la fuite réussit si le joueur n'est pas touché pendant le tour ennemi suivant. S'il est touché, la fuite échoue et le combat continue.
- Conséquences tactiques :
  - Attirer un monstre près d'une sortie avant le combat devient une tactique de prudence.
  - Les cartes défensives (Parade, Esquive) servent à couvrir une fuite.
  - L'IA cherche à toucher le fuyard (attaque à distance, charge) ; une meute de loups coupe les sorties.
- **Après une fuite réussie (décidé)** :
  - le monstre garde ses PV perdus ;
  - il reste en alerte un moment et peut poursuivre le joueur en exploration ;
  - la fuite coûte de la fatigue.
- À deux joueurs : chacun fuit pour soi ; si l'un fuit, l'autre continue seul.

### 8.3 Des combats avec un but (26/12/2026, demandé par l'auteur, réalisé)

Un combat simple reste le plus courant. Le but vient de la situation, jamais d'un tirage qu'on remarque ; il tient en une ligne sous le tour.

- **Vagues** : au milieu d'un territoire ou d'un camp, le bruit attire les autres. Ils entrent par le bord, deux par deux.
- **Voleur** : l'un d'eux a une bourse et file au troisième tour. S'il s'échappe, on peut le recroiser (§9.5).
- **Tenir** : une meute trop forte lâche prise si l'on tient quatre tours.
- **Protéger** : un marchand attaqué sur la route est sur le terrain, et les ennemis le visent aussi.
- **Rituel** : un gobelin sorcier appelle une bête ; le blesser le retarde.
  Annoncé dès le début du combat (31/12/2026) : vue rapprochée, « COMMENCE UN RITUEL », et le compte des tours sous son nom.
- **Chez Hilda, le terrain d'essai** : n'importe quelle arme contre un monstre déjà rencontré, seul ou à plusieurs, ou une série de dix
  vagues avec un record. Ni usure, ni risque, ni butin. Elle montre aussi comment changer d'arme en plein combat.
- Règles : `FightGoal`, `CombatSession.Goals`.

## 9. IA des monstres

Objectif : des monstres qui ne sont pas de simples sacs à PV qui foncent en ligne droite.

- Comportements : utility AI (chaque action reçoit un score selon le contexte) ou arbres de comportement.
- Idées :
  - Gestion du terrain : hauteur, couverture, goulets d'étranglement, ligne de vue.
  - Fuite quand le monstre est blessé ou que son moral s'effondre, appel à l'aide, embuscades.
  - Rôles en meute : tank, harceleur, soigneur, chef. Si le chef tombe, le moral du groupe chute.
  - Cibler le plus faible ou le soigneur. Garder ses distances face à un mage.
  - Réagir aux cartes à préparation : fuir la zone, interrompre, se protéger.
  - Empêcher la fuite du joueur : bloquer les sorties, toucher le fuyard.
  - Infliger des cartes de statut au bon moment (ex. le slime crache juste avant que le joueur doive fuir).
  - Personnalités par espèce : agressif, prudent, territorial, charognard.
- **Comportements par type (décidé, prototype en place)** :
  - Slime : bête et affamé, il cherche à manger et dissoudre la chair. Il fonce au contact, ne fuit pas et n'esquive pas les coups préparés.
  - Loup seul : plus malin, il se fie à son instinct et esquive les attaques puissantes (il sort de la portée d'un coup préparé), et fuit quand il est très blessé.
  - Loups en meute : ils perdent cet instinct, cherchent à encercler la proie (prise en tenaille, à l'opposé d'un allié déjà au contact) et privilégient le corps à corps.
  - Réglage par monstre dans ses données : « cherche le contact », « instinct », « chasse en meute ».
  - **Intentions affichées (prototype en place)** : pendant le tour du héros, la liste des ennemis montre le portrait de chaque monstre et ce qu'il s'apprête à faire (« VA FRAPPER : MORSURE · 3 DÉGÂTS », « VA IMPOSER : CRACHAT », « VA ESQUIVER TON COUP PRÉPARÉ », « CHERCHE À FUIR »), avec la vignette de la carte. Même logique que l'IA, sans tenir compte de la portée : c'est une annonce, pas une promesse (le monstre peut changer d'avis si le héros bouge ou le blesse).
  - **Vie du monde (prototype en place)** : le monde vit sans le héros.
    - *Querelles de territoire* : de temps en temps, un monstre part rôder vers le repaire d'une autre espèce. Collé à une autre espèce, sur le territoire de l'une des deux, il l'attaque ; chaque meute se défend ensemble. Ensuite, il rentre chez lui et s'y soigne peu à peu.
    - *Groupes d'aventuriers* (PNJ, `Data/Adventurers/`) : la Compagnie de l'Aube (barbare, mage, rôdeur) et les Lames grises (deux voleuses). Ils chassent le monstre le plus proche à leur portée, sinon font la tournée des ruines ; blessés, ils rentrent se soigner au camp. Anéanti, un groupe est remplacé au même départ plus tard. Un clic sur eux : ils saluent.
    - *Combats lointains* : calculés d'un coup avec les vraies règles et l'IA des monstres pour chaque camp (`WorldLife.ResolveSkirmish`), puis montrés comme une courte mêlée avec un emblème d'épées croisées et une annonce si le héros les voit. Les blessés le restent : un loup sorti d'une querelle arrive affaibli face au héros. Les monstres tués ainsi reviennent plus tard (seuls ceux que tue le héros disparaissent pour de bon).
    - *Ruines* : placées par la graine, à visiter en lançant les dés (§9.2). On ne ramasse plus rien en passant dessus.
    - À trancher : les aventuriers aident-ils le héros, se font-ils aider, pillent-ils les ruines avant lui ? Plus tard, c'est le serveur qui fera vivre le monde (§12).
  - Mémoire et apprentissage léger : un monstre qui a déjà vu un sort apprend à s'en méfier.
- Les monstres utilisent le même système de cartes, de PD, de moral et de fuite que le joueur. Les cartes de compétence rares qu'ils lâchent sont des techniques qu'on les a vus utiliser.
- Hors combat : écologie du monde (prédateurs et proies, migrations, nids, territoires), simulée par le serveur. Perception (vue, ouïe) pour l'aggro et l'embuscade. Les monstres trop faibles évitent les joueurs trop forts ; un monstre dont le joueur a fui reste en alerte et peut le poursuivre.

- **Correction du 23/12/2026** : un monstre qui peut tuer le fait (coup préparé compris), mord avant de reculer, et ne bouge que si cela améliore sa position. Garder des PD vaut mieux que marcher pour rien.
- **IA affinée le 25/12/2026** (demandé par l'auteur ; 60 combats par espèce et par situation, avec `--balance=habits`) :
  - **Parade** : un coup absorbé use la parade, et le suivant passe. Les monstres frappent donc toujours, mais préfèrent une cible découverte. Avant, ils s'arrêtaient dès que la parade dépassait un seul de leurs coups.
  - **Coup d'adieu** : celui qui s'enfuit frappe avant de partir, s'il lui reste de quoi rejoindre la sortie.
  - **Pas de danse** : un second déplacement dans le même tour doit vraiment rapporter. Le yéti cogne, recule, lance son rocher, et reste là.
  - **Hauteur** : ils savent qu'ils frappent plus fort depuis une butte et vont s'y placer.
  - **Proie blessée** : les rusés (instinct, meute, tireurs) visent le plus mal en point ; les brutes cognent sans choisir. Une meute se place entre une proie affaiblie et la sortie.
  - **Coups préparés (26/12/2026)** : on n'en lance presque plus dans le vide. On les garde pour une proie coincée, on s'en méfie après un
    raté, et l'on se place pour acculer l'autre contre un obstacle. Mesuré : de 43 % à 28 % de coups dans le vide.
  - Effet mesuré : débuts de partie inchangés, donjons un peu plus durs, yéti et tisseuses en bande nettement plus dangereux.

### 9.0 Bestiaire (refait le 24/12/2026, demandé par l'auteur)

**À trier (25/12/2026, décision de l'auteur)** : de *Solo Leveling*, on garde l'ambiance, pas les idées telles quelles. Les
failles n'ont pas leur place ici : elles servent à faire entrer le merveilleux dans un monde ordinaire, et le nôtre est
déjà magique. À la place, des **donjons** (§5.2), qui ont une place et une histoire dans le monde.

Univers voisin de *Solo Leveling* : mêmes grandes familles et même échelle de puissance, de E à S (étude faite sur
https://solo-leveling.fandom.com/wiki/Magic_Beasts). **Noms, silhouettes et textes sont à nous** : le jeu doit
pouvoir se vendre, on ne reprend donc aucun nom propre ni aucun personnage du manhwa.

| Rang | Espèce | Niv. | PV | À partir de (dalles) |
|---|---|---|---|---|
| E | Gobelin pillard | 1 | 11 | partout |
| E | Gobelin archer | 2 | 12 | partout |
| E | Gobelin sorcier | 3 | 16 | 10 |
| D | Loup croc-de-fer | 4 | 20 | partout |
| D | Traqueur griffe-lame | 5 | 24 | 8 |
| D | Hobgobelin | 6 | 40 | 18 |
| D | Molosse d’ombre | 6 | 32 | 14 |
| D | Golem de pierre | 7 | 62 | 22 |
| C | Chacal des ravines | 8 | 38 | 26 |
| C | Serpent bleu-venin | 9 | 48 | 30 |
| C | Tisseuse géante | 9 | 46 | 30 |
| C | Archer déchu | 10 | 44 | 36 |
| C | Loup-garou | 10 | 60 | 36 |
| C | Chevalier déchu | 11 | 66 | 42 |
| B | Scolopendre des dunes | 13 | 84 | 52 |
| B | Elfe des glaces | 14 | 74 | 62 |
| B | Ours de glace | 14 | 104 | 62 |
| B | Yéti | 15 | 112 | 70 |
| B | Fourmi soldat | 16 | 86 | 78 |
| A | Grand orc | 19 | 150 | 95 |
| A | Molosse à trois têtes | 20 | 176 | 110 |
| A | Naga | 21 | 150 | 125 |
| A | Ogre à deux têtes | 22 | 215 | 140 |
| A | Chevalier de la mort | 24 | 190 | 160 |
| S | Reine fourmi | 30 | 300 | 200 |
| S | Liche | 32 | 270 | 230 |
| S | Géant des gouffres | 34 | 420 | 260 |
| S | Dragon ancien | 40 | 520 | 320 |

- Le rang se déduit du niveau (`MonsterRanks.OfLevel`) : E ≤ 3, D ≤ 7, C ≤ 12, B ≤ 18, A ≤ 28, S au-delà.
- **Aucun équipement ni argent sur les monstres** : seulement des ressources à transformer ou à vendre. Éclats et cristaux de mana servent d'étalon entre les rangs.
- **Noyaux de monstres (décision de l'auteur, revue le 28/12/2026)** (à ne pas confondre avec le noyau de mana du héros) : les alphas, les chefs et les très grandes bêtes en portent un, pris dans la carcasse. Seul le **maître dépeceur, à la capitale**, sait l'extraire sans le briser : on le lui porte, rien ne s'envoie. Il prend un quart de la valeur, qu'on extraie ou qu'on vende. Le noyau pur est la matière des gravures ; ceux des plus grandes espèces ne se vendent pas. Règles dans `ManaCores`.
- **Graver une carte (25/12/2026, revu le 28/12/2026, réalisé)** : chez le maître dépeceur, sur-le-champ, contre un noyau pur. La carte garde un trait de la bête : second coup, critique, toile, venin, froid, braise, effroi, blocage ou soin. Un seul trait par carte, définitif ; il la suit quand elle évolue. Traits dans `Data/CardTraits/`, règles dans `CardTrait`.
- Escorte de la même espèce : `CompanionCount` sans `Companion`.
- L'expérience du héros va maintenant jusqu'au niveau 40, avec des PD en plus aux niveaux 14, 20, 26 et 32.
- **Anciennes espèces mises de côté**, prêtes à revenir : `Data/Monsters/Anciens/`, leurs modèles et leurs portraits. Leurs noms restent dans certains exemples plus anciens de ce document.
- Le danger croît avec la distance au départ (`WildDistance` dans `Data/Monsters/`). Certaines espèces ont une escorte (`Companion`).
- **Garder ses distances** (`KeepsDistance`) : mages, archers et chamans reculent avant de tirer. Corrige le mage du groupe qui se battait au corps à corps.
- **Aventuriers** : chacun se bat avec son arme et ses cartes (barbare à la hache, mage au bâton, rôdeur à l'arc, voleuses à la dague).

### 9.1 Sprint, détection et poursuite (23/12/2026, demandé par l'auteur)

Inspiration Wartales : l'exploration devient un jeu d'approche. **Le combat s'engage au contact**, plus à distance ni en changeant de dalle.

- **Sprint** (Maj par défaut) : 1,7 fois la marche, environ 6 secondes de souffle, 8 pour le retrouver. À bout de souffle, il faut en récupérer un tiers avant de repartir. 1 point d'endurance toutes les 3 secondes ; souffle deux fois plus court en fatigue forte, pas de sprint épuisé. Le groupe qui escorte suit. Réglages : `Data/fatigue_rules.tres`.
- **Détection** : chaque espèce a une portée et un angle de vue, une ouïe et une mémoire. Dans son dos, elle n'entend qu'un marcheur tout proche, mais une course s'entend 2,5 fois plus loin. Bosquets et collines cachent ; la nuit raccourcit la vue.
- **Signes** : cône de vision au sol (bleu, puis doré), « ? » quand elle se méfie, « ! » quand elle a repéré le héros. Elle prévient les siens à moins de 15 m.
- **Trois caractères** : *agressif* (charge et poursuit), *craintif* (détale plus vite qu'un sprint), *paisible* (ignore). Un monstre bien plus faible que le héros devient craintif.
- **Un bruit intrigue (30/12/2026, demandé par l'auteur, réalisé)** : courir s'entend, même dans son dos. La bête s'arrête, se demande, va voir d'où ça vient et regarde autour d'elle ; elle repère le héros, ou rentre chez elle. Le bruit seul ne la fait jamais charger, sauf tout près.
- **Une poursuite a une fin (30/12/2026)** : 30 m autour de l'endroit où elle a commencé, plus 4 m par seconde de mémoire de l'espèce, et 30 % de plus pour un alpha. Au-delà, la bête abandonne et retourne à son territoire.
- **Semer un poursuivant** : sortir de cette zone, le distancer jusqu'à ce qu'il perde la trace, ou rejoindre un camp ou un village.
- **Initiative** : voir §9.1 bis.
- **Cerf de brume** (`mist_stag`) : première proie craintive. Seule une marche dans son angle mort permet de l'attraper. Il lâche du bois de brume, bien payé, et cherche à fuir pendant le combat.
- Règles : `World/Stalking.cs` et `Progression/Breath.cs`. À deux, les monstres traquent de la même façon le plus proche des deux joueurs (25/12/2026).

### 9.1 bis Discrétion, surprise et maintien (24/12/2026, demandé par l'auteur, réalisé)

- **S'accroupir** (Ctrl, réglable) : deux fois plus lent, presque silencieux, vu de moins loin. Immobile, encore moins. Les bords de l'écran s'assombrissent.
- **Se méfier avant de se retourner** : une créature dresse d'abord l'oreille (« ? ») ; elle ne se retourne que si le soupçon monte.
- **Flair** : les bêtes sentent, même de dos (`SmellRange` de chaque monstre). Un bandit se surprend facilement, un loup de justesse, un alpha (sens +15 %) presque jamais.
- **Repaires** : chaque bandit a une occupation logique (dés, boisson, fouille, guet, sieste) et regarde ce qu'il fait. Aux dés, le partenaire fait face : il faut choisir son angle. Être vu donne l'alarme à toute la salle.
- **Attaque furtive** : accroupi, non repéré, à moins de 2,6 m. Le héros commence, et ses coups font **+20 %** au premier tour.
- **Qui se lance le premier joue le premier.** Un monstre qui charge commence toujours. Selon sa vitesse et le terrain (bois, grotte, nuit), il peut partir au contact, donc frapper dès son premier tour.
- **Maintenir la touche** : attaquer (0,35 s) et récolter (0,75 s) se font en gardant la touche appuyée ; un cercle se remplit sur la cible. Parler, ouvrir une porte restent immédiats.
- **Coup critique** : la règle existait (× 1,5, tiré coup par coup). Il a maintenant son éclat doré, son ralenti, sa secousse ; les cartes d'attaque affichent la chance. Chances par arme : bâton et grimoire 5 %, épée usée et hache 8 %, épée courte 10 %, épée d'acier 12 %. Loups, chacals, molosses, ours et yétis : 6 %.
- Règles : `World/Stalking.cs`, `World/CombatArenaGenerator.cs`, `Living/DenPlan.cs`, `Feel/HoldGauge.cs`.

### 9.2 Visiter les ruines (24/12/2026, demandé par l'auteur, réalisé)

- Au pied des ruines, le jeu **propose** de les visiter. On voit ses chances avant de lancer, et on peut renoncer sans rien perdre.
- **Deux dés à six faces, plus des bonus, contre un score à battre** : 6 en doux, 7 en normal, 8 en rude ; un ou deux de plus loin du départ. Double 1 rate toujours, double 6 réussit toujours. Se préparer compte : connaître le lieu (une rumeur), être accompagné, venir de jour et reposé.
- **Réussi** : le butin, à prendre soi-même (§9.2 bis). **Raté** : l'alpha de l'espèce la plus proche se réveille, plus fort que ceux de son niveau. Il garde les ruines jusqu'à ce qu'on le batte ; le butin est alors au vainqueur. Un raté coûte donc un combat, jamais le butin.
- Le tirage dépend de la graine du monde et du lieu : recharger la partie ne change rien.
- **Difficulté** (Options) : douce, normale, rude. Elle change le score à battre, les dégâts des monstres et l'alpha. Réglée avec `--balance`.
- **Droits** : lancer des dés contre un score est une mécanique, et une mécanique n'est en principe pas protégée. Les noms, logos et textes le sont (« Donjons & Dragons », « d20 System »…) : on n'en reprend aucun. (Ce n'est pas un avis de juriste.)

### 9.2 bis Ramasser soi-même (30/12/2026, demandé par l'auteur, réalisé)

- Rien n'entre plus tout seul dans le sac : après un combat ou une fouille, un sac est posé par terre. On l'ouvre, on prend ce qu'on veut, on laisse le reste.
- **Sur les bêtes** : cinq minutes pour le héros, puis deux où les aventuriers de passage se servent, puis plus rien. **Dans un lieu** : il attend que l'endroit se remplisse de nouveau, quatre jours plus tard.
- C'est du temps de jeu : la pause l'arrête, une nuit de sommeil non. Règles : `LootHeap`.
- **Le bilan de combat est replié** : des icônes et des « + ». Un clic le déplie, carte par carte.

### 9.3 Bêtes de région (27/12/2026, validé par l'auteur, réalisé ; noms et textes provisoires)

Autour de chaque village à relever vivent deux espèces qu'on ne voit nulle part ailleurs. Six territoires sur dix sont à elles.

| Région | Espèce | Niv. | Ce qu'elle fait |
|---|---|---|---|
| Les Essarts | Rampe-ronce | 4 | couvre le sol de ronces |
| Les Essarts | Sanglier-souche | 5 | charge tout droit |
| Valronce | Frelon des vergers | 6 | pique et recule, venin |
| Valronce | Ours-ruche | 9 | se soigne au miel |
| Hauteclame | Bélier cornebloc | 8 | charge et repousse |
| Hauteclame | Scarabée d'orage | 10 | foudre, dangereux près de l'eau |

- Données, textes et images : `Tools/generer_betes_region.py`, `Tools/blender/generer_monstres.py`.

### 9.4 Grandes bêtes rares (27/12/2026, validé par l'auteur, réalisé ; noms et textes provisoires)

- **Une par région** : Vieille-Racine (niv. 8), la Reine ambrée (12), Cornefoudre (14).
- **On la suit** : une rumeur, puis deux traces à lire sur le terrain ; chacune dit de quel côté chercher la suite. La bête attend au bout.
- **Combat en deux temps** : un grand coup annoncé un tour d'avance, puis la colère à mi-vie. La Reine appelle ses frelons,
  Cornefoudre fait venir la pluie, et sa foudre court partout.
- **Une pièce rare chacune**, qu'on ne trouve pas ailleurs : Couronne d'écorce, Goutte de la Reine, Éclat de Cornefoudre.
- Elle revient quatorze jours plus tard, sans la pièce rare. Personne n'est en danger en attendant.
- Mesuré : perdu deux niveaux trop bas, gagné de justesse à son niveau.
- Règles : `GreatBeasts` ; données dans `Data/Greats/`.

### 9.4 bis Le Rieur, la bête qui te bat (28/12/2026, demandé par l'auteur, réalisé ; nom et textes provisoires)

- Un grand loup de niveau 12 rôde à quelques dalles du village de départ. Il gagne, sourit, laisse le héros à 1 PV avec une cicatrice, et s'en va : pas d'écran de mort.
- On lit ce qu'on lui a pris, et son record. Il redevient accessible vers le niveau 8 ou 9. Vaincu, il laisse son croc (+4 dégâts au coup appuyé). On apprend qu'il existe par la taverne ou en le croisant.

### 9.5 Ceux qui reviennent (26/12/2026, validé par l'auteur, réalisé)

- Un bandit ou un gobelin qui s'échappe, ou qui nous met à terre, devient quelqu'un : un nom, une marque, un ou deux niveaux de plus.
- S'il a gagné, il emporte une arme de rechange (jamais celle en main) et la porte sur lui. On la reprend en le battant.
- On n'en est pas averti : on en entend parler à la taverne, qui marque l'endroit sur la carte, ou on tombe dessus deux jours plus tard.
- Deux à la fois au plus, quatre niveaux de plus au plus.
- **Volontairement simple** : pas de hiérarchie entre eux, pas de promotions, pas de souvenirs récités. Warner Bros. détient un brevet
  sur un tel système (« Nemesis ») ; on reste loin de ce qu'il décrit.
- Règles : `Fugitives`.

### 9.6 Se rendre (30/12/2026, demandé par l'auteur, réalisé)

- Le **dernier gobelin ou bandit debout**, sous 40 % de ses PV, lâche parfois son arme (six fois sur dix, une seule fois par combat) et
  propose sa bourse ou sa cachette. L'épargner termine le combat, sans son expérience ni son butin.
- **Un sur trois ment**, et sa phrase le trahit : la bourse qui ne tinte pas, les doigts croisés, « personne ne t'y attend ». La bourse
  d'un menteur est vide ; sa cachette est vraie, mais deux des siens la gardent. Un honnête ne revient pas se venger.
- Pas à deux, ni sous terre. Règles : `Plea`, `CombatSession.TrySpare`. Textes : `Data/Pleas/`.

### 9.7 Arriver au milieu d'une bagarre (30/12/2026, demandé par l'auteur, réalisé)

- Deux bandes qui se battent en vue du héros tiennent une quarantaine de secondes. On peut **attendre** (il en restera moins), **aider un
  camp** (il se bat à côté, prend sa part, puis s'en va sans attaquer), ou **taper sur tout le monde** (trois camps, qui se frappent entre eux).
- Ce que l'autre bande abat ne rapporte rien. Mesuré : aider est sûr ; taper sur tout le monde est un pari au niveau 1, sans danger au 5.
- À deux joueurs, ces mêlées restent fermées. Règles : `Team.Rivals`, `WorldController.Melee`.

## 10. Guilde d'aventuriers (premier prototype en place)

Grandes lignes posées, détails à venir.

- Guilde d'aventuriers dans les villes : tableau de quêtes, comme dans les isekai.
- **Rang d'aventurier** : il monte en fonction des quêtes réussies. Il donne accès à des quêtes plus difficiles et mieux récompensées (et sans doute à d'autres avantages : zones, marchands, groupes).
- **Quêtes renouvelées** : le tableau se renouvelle avec le temps et selon l'état du monde persistant (ex. une meute de loups prolifère → quête de chasse ; une caravane doit partir → quête d'escorte).
- **Groupes d'aventuriers PNJ** : des groupes proposent au joueur de les rejoindre pour une quête. Ces groupes évoluent et changent avec le temps (membres qui progressent, partent, meurent, nouveaux groupes). Lien fort avec le monde vivant et les PNJ (§11).
- **Compagnies du monde (25/12/2026, demandé par l'auteur, réalisé)** : une dizaine de compagnies vivent sans le joueur.
  - Elles prennent les annonces de leur rang, parfois un rang au-dessus. Elles estiment leurs chances d'abord : sous 20 % elles refusent, de 20 à 35 % elles tentent une fois sur quatre, et le risque paie mieux.
  - Elles gagnent de l'expérience, montent de rang, perdent des membres, disparaissent ; des débutants prennent la place. Mesuré : 77 à 93 % de chasses réussies à leur rang, 42 à 61 % des donjons et repaires.
  - Les groupes visibles sont des compagnies aussi : leurs combats sont joués sur place, jamais calculés. Règles dans `Companies` et `CrewBattle`.
- **Entrer dans le combat d'un groupe (25/12/2026, demandé par l'auteur, réalisé)** : un groupe en vue qui attaque attend 45 secondes, ouvert à une aide. Si le héros entre, 30 secondes de préparation, entières. Dans l'autre sens, un groupe voisin peut proposer son aide pendant la préparation du héros, qui accepte ou refuse.
  - **Icônes en exploration** (`FightSigns`, règle dans `FightDoor`) : vert et « + », on peut entrer ; or et chevrons, s'approcher ; violet et réserve vide, trop épuisé ; rouge et croix, ce groupe en veut au héros ; gris et cadenas, déjà engagé ou entre monstres. Le cercle se vide jusqu'à l'assaut.
- **Gains toujours partagés (25/12/2026, règle de l'auteur)** : dès qu'on se bat avec d'autres, l'expérience des monstres se divise entre tous ceux qui se sont battus, même tombés, et chaque objet du butin, noyau compris, est tiré au sort entre ceux qui sont encore debout. L'expérience des cartes reste à qui les joue. Pas de partage avec l'invité en ligne, qui a sa propre récompense.
- **Contrainte anti-farm** : les quêtes de bas niveau ne doivent pas pouvoir être enchaînées sans limite (renouvellement dans le temps, faible récompense hors de son rang, fatigue).
- **Prototype en place (12/12/2026)** : premier village, le « Hameau de la Croisée » (nom provisoire, `Data/Villages/first_village.tres`), lieu sûr sans brouillard que les monstres n'approchent pas. On y entre d'un clic. Trois onglets :
  - *Guilde* : tableau de 4 quêtes (`Data/Quests/`) : 2 chasses (slimes, loups), 2 collectes (peaux de loup, relique des ruines). 3 quêtes au plus en même temps. Une chasse ne compte que les monstres tués après l'avoir acceptée ; une collecte prend les objets dans le sac. Récompense : couronnes, XP du personnage, points de rang. Rangs F → S (seuils 20, 60, 150, 300, 600, 1000 points) ; les quêtes de rang E sont fermées au rang F. Une quête rendue revient au tableau après quelques minutes de jeu (anti-farm).
  - *Marchand* : rachète le butin au prix de chaque objet (champ « Price » des objets).
  - *Auberge* : 10 couronnes la nuit, PV et endurance au maximum (le feu de camp plafonne l'endurance).
  - Monnaie provisoire : la couronne (15 au départ). Les repaires vidés par le héros se repeuplent au bout de 4 minutes, pour que les chasses restent possibles.
  - *Ajouts du 14/12/2026* : le marchand vend rations (+25 endurance), potions (+15 PV), kits de campement, l'arc de chasse et le bouclier rond ; onglets *Habitants* (routines et dialogues, §11) et *Entraînement* (Souffle long : fatigue −25 % ; Réserve : garder 2 PD d'un tour à l'autre) ; la guilde permet d'engager un groupe d'aventuriers comme escorte (12 couronnes par membre, 10 minutes). Deux quêtes de plus : le Loup alpha (rang D) et le Limon venimeux.
- **Ordres aux alliés (25/12/2026, demandé par l'auteur, réalisé)** : en composant son tour, le héros donne une consigne gratuite, valable jusqu'à la suivante. *Protégez-moi* (F1) : ils restent près de lui, et celui qui est à côté prend un coup à sa place, une fois par tour. *Tous sur lui* (F2) : la même cible pour tous. *Reculez* (F3) : ils s'écartent sans quitter le combat. Ils jouent toujours eux-mêmes, on ne les pilote pas.
- Questions à traiter plus tard : comment les PNJ d'un groupe combattent-ils à nos côtés (alliés contrôlés par l'IA dans le combat au tour par tour) ? Les groupes partagent-ils le butin ? Peut-on recruter durablement des PNJ ?

### 10.1 Métiers, marchands et récolte (23/12/2026, demandé par l'auteur)

- **Récolte** : bûcheron, mineur, herboriste. Les ressources poussent au bord des arbres, des rochers et des collines, se cueillent avec E et repoussent avec le temps. **On ne voit que ce que son métier sait reconnaître** (29/12/2026, idée de l'auteur) : ayapana, goyavier et vacoa dès le début, dont deux vacoas toujours près du départ ; le reste apparaît dans le monde au niveau voulu, avec du nouveau jusqu'aux derniers niveaux (vanille, letchi, tamarin, veine de mana, filon profond).
- **Les plantes viennent de La Réunion** (27/12/2026, demande de l'auteur), noms et formes, chacune dans son rôle : médicinales (ayapana,
  curcuma, faham), à parfum (géranium rosat, vanille), à fruits (goyavier, combava, letchi), à tresser (vacoa), à bois (tamarin des hauts,
  calumet). Modèles : `Tools/blender/generer_flore.py`.
- **Pratiquer fait progresser** : chaque récolte et chaque fabrication donne de l'XP au métier, affichée à l'écran. Le bois et le minerai se prennent à la hache et à la pioche, les plantes un genou au sol.
- **Chaque chose à sa place (31/12/2026, demandé par l'auteur)** : ce qui se récolte au premier niveau pousse autour des premiers villages ; plus c'est exigeant, plus c'est loin.
- **Camelote (31/12/2026, demandé par l'auteur)** : chaque monstre laisse parfois une bricole qui ne sert qu'à être vendue ; le marchand qui achète de tout prend la camelote d'un seul clic.
- **Production** : forgeron, sculpteur, alchimiste, cuisinier, tanneur. Certaines recettes se font partout, d'autres près d'un feu, les autres à l'atelier du hameau (touche K : métiers).
- **Viser l'étoile** (29/12/2026, refait le 31/12/2026, demandé par l'auteur ; règles : `HammerWork`) : une étoile se pose sur la matière, un cercle se referme sur elle, jamais à la même vitesse ; on frappe quand il la touche, comme une parade. Trois coups justes sur quatre : belle pièce (20 % de solidité en plus, ou la moitié du lot en plus). Quatre : pièce parfaite (40 % de solidité, un dégât ou deux PV de plus, ou le double du lot). Rater ou passer (Échap) donne la pièce normale, sans rien perdre.
- **Les débuts se font sans atelier** (29/12/2026, remarque de l'auteur) : à froid, une pierre plate et un maillet de fortune, en plein jour ; l'alchimie se pile au mortier, partout. La forge et son feu n'apparaissent que pour les pièces qui demandent un maître.
- **Cataplasme** (alchimiste niveau 1) : retire des cartes de statut en combat.
- **Recettes secrètes, à mériter** : potion de soin, boucle de pierre de lune, pendentif en bois de cerf, ceinture d'alchimiste. Trois voies : un bon niveau de métier, une recette rare trouvée dans les ruines, ou devenir apprenti d'un maître (niveau minimum et couronnes).
- **Aucun choix définitif** : on peut pratiquer tous les métiers, comme on peut mêler les armes.
- **Marchands (revu le 25/12/2026, demandé par l'auteur)** : on traite avec **une personne, devant elle**, pour ce qu'elle vend ; on ne voit jamais les marchandises des autres. Le bazar (Odric, Zélie, Hermeline) rachète tout et vend ce que personne d'autre ne vend ; un spécialiste (Corvin et ses fioles, Marthe et ses rations, Garrun et son fer…) ne s'intéresse qu'à son domaine et le paie un peu mieux.
- **Horaires** : chacun vend à son poste, aux heures de son emploi du temps. À table il refuse, la nuit il dort : l'étal est bâché, et on apprend où il est et quand il revient. Seules la guilde (bandages à l'infirmerie) et les tavernes servent à toute heure. L'atelier et le mannequin restent à disposition.
- **À la souris** : clic gauche sur l'étal = acheter (Maj : choisir combien) ; Alt + clic gauche, ou clic droit, dans le sac = vendre. **Une pile demande combien, montre la somme, et attend la confirmation** ; un objet seul se vend aussitôt. Le survol montre le détail. Le dernier échange se reprend au même prix tant qu'on n'est pas parti. « ! » : une quête demande cet objet. Le clavier choisit une case, puis un bouton.
- **Les prix se lisent en pièces dessinées** (cuivre, argent, or, platine), jamais en toutes lettres. Ce sont des caractères de `coins.ttf` (`Coins.Text`) : ils passent dans n'importe quel texte.
- **Le sac se range** : R par type (tenue, consommables, matériaux), T réunit les piles, X (ou Maj + clic) en sépare une ; on les déplace aussi à la souris. L'ordre voulu est sauvegardé (`BagLayout`). Une pile séparée n'est qu'un rangement : quêtes et recettes comptent toujours le total.
- **Coffre à la maison familiale** : on y dépose objets et armes, sans limite et sans poids. En échange, ce qui y dort ne sert ni aux recettes ni aux quêtes : il faut repasser le prendre. Il suit le personnage, pas le monde (`Stash`, `HeroSave.Chest`).
- **Règles et données** : `Trader`, `MerchantStore`, `Market` ; `Wares`, `SellsEverythingElse`, `WorkingPlaces` et `Teaches` dans `Data/Villagers/*.tres`.
- **Idées pour la suite** : chasseur (pièges), cartographe, éleveur.
- **Graveur de runes (idée de l'auteur, 28/12/2026, pour plus tard)** : on grave une rune sur une arme ou une pièce d'armure avec un noyau pur ; l'aura est ce que la rune dégage, plus vive selon la bête. La rune se voit sur le modèle (les pièces et les lames ont gardé des surfaces planes pour elle). Un métier et un geste, pas un pouvoir gratuit.

### 10.2 Centre de formation (23/12/2026, demandé par l'auteur)

Une nouvelle partie commence devant la halle de formation. **Revue le 31/12/2026 (demande de l'auteur : un vrai tutoriel, obligatoire la première fois).** Cinq étapes : rejoindre Hilda, le combat guidé, la tenue, le bandage à la ceinture, la vraie épée.

- **Hilda mène** : elle parle dès qu'on approche, ramène qui s'éloigne de plus de 20 m, et le combat suit. « PASSER » n'apparaît que si la formation a déjà été finie sur cet ordinateur.
- **Le combat guidé** (`FightLesson`) : choisir sa case, être prêt, s'approcher, jouer une carte, se mettre en garde, valider, parer. Un geste à la fois, une phrase et une flèche ; ni sablier ni préparation chronométrée ; valider ne répond pas tant que le geste n'est pas fait. L'anneau y est 2,2 fois plus lent et deux fois plus large ; après trois coups reçus sans parade, on passe à la suite. Le mannequin y a 14 PV, pour rendre au moins un coup.
- **Une démonstration par métier** : au premier petit jeu, deux coups se donnent seuls, au ralenti, avec « CLIC ! » au bon moment, puis « À TOI ». Un clic prend la main tout de suite. Pareil pour la première ligne de pêche.
- **Pas de vidéo** : on apprend en faisant. Métiers, pêche et quêtes s'expliquent en une phrase la première fois qu'on s'en sert (`LessonBook`, gardé avec le personnage), en bas à gauche, sans rien arrêter. Cueillir, fabriquer et essayer une arme ne sont donc plus des étapes ; une partie arrêtée là reprend à la tenue.
- **Quand la formation change** (`Tutorial.Version`, à augmenter à la main) : la copie de l'auteur la lui remontre à « CONTINUER », dans une partie à part où rien n'est écrit, puis rouvre la sienne. Les joueurs, eux, ne la refont jamais.

Le râtelier reste ouvert : on peut y essayer une arme avant de l'acheter. Le combat d'entraînement ne fatigue pas et ne rapporte rien.

**Les premiers jours (26/12/2026, validé par l'auteur, réalisé).** Après la formation, sept pas, un seul à la fois : on fait la chose, on va la raconter,
la personne donne un petit quelque chose et présente la nouveauté suivante. Une ligne sous le cadre du héros, un « ! » au-dessus de la
personne, un repère sur la boussole ; aucune bannière.

| Pas | On le raconte à | Ce qu'on y gagne | Ce qui est présenté |
|---|---|---|---|
| Première bête | Hilda | un arc de fortune | changer d'arme en combat |
| Changer d'arme | Garin | trousse et pierre à aiguiser | usure, puis la guilde |
| Premier contrat rendu | Elwen | potion, pièces | combats à but, compétences |
| Première compétence | Ysane | un repas, deux plantes | métiers |
| Première fabrication | Marthe | kit de camp, pièces | versions des cartes |
| Première carte transformée | Hilda | potion et bandage | grand coup des maîtres |
| Un combat gagné en donjon | Garin | pièces, ration | le reste du monde |

Ce qui a été fait en avance compte. On peut dire à Hilda qu'on connaît le chemin : plus aucun rappel. Ni ceux qui passent la formation, ni les
anciennes parties ne les voient. Fiches dans `Data/FirstDays/`, règles dans `FirstDays`. Textes provisoires.

### 10.2 bis Le début, réglé sur une vraie partie (29/12/2026, journal lu avec l'accord de l'auteur)

- L'auteur partait se battre avec l'épée en bois sans finir la formation, qui restait bloquée sur le mannequin. Désormais, vaincre une vraie bête passe les leçons : Hilda attend avec l'épée et la tenue.
- Il enchaînait trois combats à 11 PV sur 30 : jusqu'au niveau 3, sous 40 % des PV, la ligne d'objectif dit où dormir.
- Équilibre mesuré avant et après les nouvelles règles : les groupes sont un peu plus jouables aux niveaux 1 à 3, le reste ne bouge pas.

### 10.3 La mort (23/12/2026, demandé par l'auteur)

L'expérience du combat est toujours perdue. Le joueur choisit ensuite où il se réveille :

| Lieu | Couronnes | PV | Endurance |
|---|---|---|---|
| Hameau | −25 % de la bourse | 60 % | 50 % |
| Auberge | deux nuits | 100 % | 100 % |
| Guilde | rien | 40 % | 25 % |
| Sur place, relevé par un soigneur | 3 + niveau | 50 % | inchangée |

Le soigneur n'est proposé que si un groupe qui en compte un est à 4 dalles ou moins, et il choisit d'aider 65 fois sur 100.

**Les scènes du réveil (31/12/2026, demandé par l'auteur, réalisé).** On ne réapparaît plus debout : chaque choix a sa scène, qu'une
touche passe, et un choix impossible ne s'affiche pas (ni grisé, ni barré). Guilde : deux aventuriers épaulent le héros jusqu'à un lit de camp de
l'**infirmerie**, une pièce derrière le hall, avec son médecin (un par village). Auberge : un lit, dans une vraie chambre. Hameau : à
terre près du marché, un passant prend sa part et file. Sur place : le soigneur s'agit au-dessus de lui, puis on se relève.

### 10.4 Débuts des métiers, forge et maîtres (23/12/2026, demandé par l'auteur, réalisé)

- **Règle** : la plupart des premières recettes d'un métier se font **sans établi** ; les suivantes en demandent un. On ne forge pas une arme de fer sans forge ; une arme de fortune, si (§7.18).
- **Maîtres** : un maître n'accepte un élève qu'à partir d'un niveau minimum de métier.
- **Travail à froid (réalisé)** : le forgeron débute sans feu et n'importe où : tailler une pierre à aiguiser, redresser une lame tordue (trouvée sur les gobelins, bandits et squelettes), marteler une boucle de cuivre.
- **Le maître ouvre la forge (réalisé)** : les armes et l'acier demandent l'accord d'un maître, qui exige un niveau minimum et une pièce de sa main. Les anciennes parties gardent leur accès. Règles : `MasterTrial` et `Crafts`, données dans `Data/catalog.tres`.
- **Un maître pour chaque métier de fabrication (25/12/2026, demandé par l'auteur, réalisé)** : forge (Garrun, Ferrand), cuir (Odric, Zélie, Odile), bois (Garin, Ségolène), fioles (Corvin, Aliette), cuisine (Marthe, Gerda, Baudouin). On va lui parler ; il veut le niveau 2 et une pièce. Noms et rôles à valider par l'auteur.
- **Avant le maître** : trois façons d'avancer. *Essayer* : la première fabrication ou cueillette de chaque sorte apprend le double. *Rendre service* : un coup de main par jour et par métier, payé en savoir et en pièces ; deux jours suffisent pour oser se présenter. *Pratiquer* : mais une pièce devenue trop facile apprend de moins en moins.
- **Titres** : curieux (sans maître), novice (admis), apprenti (niveau 3), compagnon (4), artisan (5), maître (6). Paliers : 12, 40, 100, 220 et 420 XP.
- **Du nouveau à chaque niveau** : aucun métier de fabrication n'a de niveau vide jusqu'au cinquième (contrôlé automatiquement, comme le nombre de pièces à faire par niveau : douze au plus). Récolte : chaque niveau au-dessus du nécessaire donne 20 % de chances d'un exemplaire de plus ; le bûcheron trouve le bois de cœur au niveau 3.
- **Pierre à aiguiser** : aiguise l'arme pour le prochain combat.
- **Au plus vite (30/12/2026, demandé par l'auteur, réalisé)** : sans atelier, un second bouton fabrique sans le petit jeu ; jamais de pièce parfaite par ce chemin. Dans le petit jeu, une ligne dit quoi faire (« ATTENDS LA LUEUR », « CLIC : FRAPPE ! ») ; quatre coups sur quatre dans la lueur font la pièce parfaite.
- **Les fruits soignent hors combat** : goyavier +2 PV, letchi +4 PV.
- **Gestes à la première personne (réalisé)** : marteler et panser se voient dans les mains du héros (`HandsStage`) ; ÉCHAP passe le geste.

### 10.5 Hall de guilde et tableau de quêtes (23/12/2026, demandé par l'auteur, réalisé)

- Les quêtes se prennent dans le **hall de la guilde**, sur le tableau. C'est là que le joueur se trouve **après le tutoriel**.
- **Vue à la première personne** : on voit le tableau et sa propre main qui s'y promène. Chaque quête est un petit papier, que l'on **arrache** pour l'accepter.
- Plusieurs quêtes par rang d'aventurier. Seules celles à **un rang d'écart** au plus du nôtre sont faisables.
- **D'autres mains** prennent aussi des papiers : une quête part toutes les 30 secondes si le joueur ne réagit pas.
- Il reste toujours **au moins une quête de chaque rang autour du nôtre**.
- Le tableau se remplit de nouveau **chaque jour**.
- **Le hall** est une salle à part (`Scenes/Town/GuildHall.tscn`), posée loin sous le monde ; on y entre par la porte de la grande maison du hameau, après un court passage au noir. Le monde reste figé pendant la visite, comme dans le hameau.
- **Il vit** (refait le 24/12/2026, demandé par l'auteur) : c'est un lieu où l'on revient souvent, il doit donner envie. Des groupes entrent, s'attablent, boivent, rient et trinquent pendant que d'autres lisent les annonces, puis vont arracher une quête et repartent. Il y a plus de monde le soir.
  - **Le bar** : Hedda, ancienne aventurière, et ses clients sur les tabourets. (Bram et Marthe sont à la taverne du village depuis le 24/12/2026.)
  - **Tables** longues, carrées et rondes. Au fond, de petites tables pour une personne : des **encapuchonnés solitaires**, que personne ne rejoint. Tout le monde ne veut pas boire accompagné.
  - **Ce qu'on a devant soi** : à boire, à manger, ou ses affaires (livre, bourse, casque, dés, luth) ; certains n'ont rien.
  - **À table, on se parle** (24/12/2026, demandé par l'auteur). Chaque tablée joue de petites scènes, jamais deux fois la même de suite : une discussion où l'on se répond, une histoire qui fait rire tout le monde, une dispute qu'un troisième tranche, un secret, une tournée, un moment à écouter la musique. Les têtes se tournent vraiment vers celui qui parle.
  - **Trinquer** : l'un réclame le silence de deux coups de chope sur la table, puis toutes les chopes frappent, se tendent vers le milieu, et on boit. Ceux qui rentrent d'une quête ratée lèvent la leur sans un mot et ne rient pas.
  - **Trois serveuses** (Nella, Oriane, Tansy). Adultes, décemment vêtues. Elles n'attendent jamais dans la salle : elles sortent des **cuisines** avec les plats, servent, débarrassent, et y retournent. De temps en temps, une petite tournée pour échanger deux mots avec une table. Un client qui a soif lève le bras.
  - **Les cuisines** sont une arrière-salle où le joueur n'entre pas : on n'en voit que le fourneau et les jambons, par-dessus deux demi-battants qui claquent.
  - **Joslin, le barde, fait la musique** : elle part de son luth, forte près de l'estrade, lointaine dans le coin opposé. Entre deux airs, il salue, la salle applaudit, et il accorde. La nuit, il joue plus bas. Quand on lui parle, il baisse le ton.
  - Un chat, un feu de cheminée.
- **Chaque papier a son auteur**, son écriture (trois mains différentes) et le sceau de cire de son rang. Les quêtes sont écrites par des gens du pays, pas par « la guilde ».
- **Le comptoir de Lysette** (24/12/2026, demandé par l'auteur).
  - **Plus de validation (28/12/2026, demandé par l'auteur)** : un papier arraché, et la quête commence. On ne passe la voir que si l'on veut.
  - Elle donne, si on le lui demande, un **conseil écrit pour cette quête-là**, avec douceur (`Advice` de chaque quête ; ses autres phrases : `Data/Villages/counter_talk.tres`).
  - C'est à elle aussi que la quête se **rend**, et à elle qu'on dit qu'on y **renonce** : le papier retourne à sa place au tableau. Sans marque si rien n'était commencé.
- Elwen, à côté, présente les groupes à engager.
- Règles dans la simulation : `QuestBoard` (papiers, jour, qui peut prendre quoi), `HallLife` (allées et venues), `TableTalk` (conversations) et `HallService` (commandes, vaisselle, ménage). Affichage : `GuildHallView` et sa base `TavernView`, `HallCrowd`, `HallStaff`, `HallBard`, `HallTable`, `SwingDoor`, `HeadTurn`, `QuestBoardView`.
- **Les tavernes reprennent tout cela** (demandé par l'auteur) : mode d'emploi au §10.5.1.
- Interprétations de Claude, à confirmer : « niveau d'aventurier » = rang de guilde ; un jour = un jour du jeu.
- **Le tableau est grand, haut et en désordre** : papiers usés, de travers, qui se chevauchent, mêlés de petites annonces sans récompense. Arracher un papier laisse la punaise et son bout déchiré.

#### 10.5.1 Faire une taverne

Demandé par l'auteur le 24/12/2026, réalisé : **chaque village a sa taverne**, tenue et fréquentée par les gens du lieu. Première : **Le Chaudron Bavard**, au Hameau de la Croisée, à côté du hall de la guilde.

**Qui s'y trouve**

- Le jour, surtout les **gens du pays** (paysans, bûcheron, fileuse, ancien), chacun avec ses couleurs et sa tête. Le soir, les **groupes d'aventuriers de passage** les rejoignent. La nuit, ils **montent se coucher** par l'escalier et redescendent le matin, quand les gens du pays, eux, rentrent chez eux.
- Bram au bar et Marthe pour les chambres, Runa et Solveig au service, Isaure au luth. Au hall de la guilde, c'est désormais **Hedda** qui tient le bar.

**Ce que font les gens va avec ce qu'ils ont devant eux** (règle : `TableTalk.Suits`). On ne joue aux dés que s'il y a des dés, on lit si l'on a un livre, on compte sa bourse, on astique son casque avec un chiffon. On mange le ragoût à la cuillère et la viande au pilon, on se sert à la bouteille et on boit au gobelet. Si l'objet a disparu entre-temps, on écoute, les mains vides.

**Le décor** est tiré au sort, mais toujours le même pour une taverne donnée (`DecorSeed`) : trophées de chasse, tableaux, tentures, étagères, filets, tonneaux, caisses, sacs. Il y a toujours au moins deux trophées, un tableau et des tonneaux.

**Les armes** se déposent en entrant aux deux **râteliers** près de la porte, et se reprennent en sortant. Râteliers pleins : l'arme va sous la table. Les solitaires gardent la leur.

**Les tables** sont serrées : les bancs se touchent presque.

**Les bagarres** (à partir de 17 h, s'il y a au moins dix personnes assises, toutes les 4 à 9 minutes environ) : l'un se lève et bouscule l'autre, la chope se renverse, le ton monte, trois à cinq coups partent, dont certains parés. La salle regarde et encourage. Le tenancier les sépare, ils se serrent la main, et c'est la **tournée générale** : les serveuses courent, et toute la salle trinque. Personne n'est blessé. Le héros regarde : il ne peut pas s'en mêler pour l'instant.

**Ajouter la taverne d'un autre village** (aucun code à écrire) :

1. créer un `TavernResource` dans `Data/Taverns/` : nom, salle (`Scenes/Town/Tavern.tscn` ou une copie), `DecorSeed` (un autre nombre donne un autre décor), airs du barde, habitués ;
2. le mettre dans le champ `Tavern` du village, avec ses habitants : `Post` `bar`, `bar_end`, `kitchen_1`, `kitchen_2` ou `stage`, et lieu d'emploi du temps `tavern` (le hall de la guilde, c'est `guild`) ;
3. dans le hameau, un repère `tavern_door` dans `Places` et une interaction `TavernDoor` devant la porte.

Pour une salle d'une autre forme, copier `Tavern.tscn` et garder dans `Places` : `door`, `hero`, `bar`, `bar_gate` (par où l'on sort de derrière le bar), `barrel_1`, `barrel_2`, `stage`, `kitchen_door`, `kitchen_in`, un `kitchen_N` par serveuse, et `stairs`, `stairs_top` s'il y a des chambres. Les repères sous `Decor` disent où accrocher (métadonnées `width`, et `floor` pour ce qui se pose au sol) ; les `Furniture/Rack…` sont les râteliers. Vaisselle et objets : `Data/Taverns/ware.tres` ; décors possibles : `decor.tres` ; répliques des bagarres : `brawl_lines.tres`.

Règles dans la simulation : `TavernBrawl` (déroulé des bagarres), `TavernDecor` (tirage du décor), `HallLife` (gens du pays, chambres). Affichage : `HallCrowd.Brawl`, `WeaponRack`, `TavernFurnisher`.

#### 10.5.2 À quoi sert une taverne (24/12/2026, demandé par l'auteur, réalisé)

- **Rumeurs** : offrir une tournée à une tablée. Elle raconte quelque chose de vrai (ruines, monstre remarquable, groupe en difficulté), aussitôt inscrit sur la carte. Une tablée ne parle qu'une fois par jour ; une rumeur s'efface quand elle n'a plus d'objet.
- **Le Treize** (jeu inventé) : s'approcher de 13 sans le dépasser, l'autre s'arrête à 10. Mises de 1, 3 ou 5 cuivre, quatre parties par jour. C'est un passe-temps, pas un métier.
- **Repas** : un plat à la fois, un petit bonus pour une journée du jeu.
- **Bagarres** : séparer (aux dés), parier, ou s'en mêler, dehors et à mains nues. Personne n'en meurt. La **réputation** au village change, et avec elle les prix.
- **À surveiller** : les jeux d'argent simulés peuvent relever l'âge conseillé (PEGI). Jamais d'argent réel. Le héros a seize ans : il paie la tournée, il boit du jus de pomme.

#### 10.5.3 Une seule annonce rouge au tableau (24/12/2026)

- Plus aucune quête prioritaire n'apparaît en exploration. Le tableau est revu le matin ; il porte au plus une annonce rouge, que l'on découvre en le lisant.

### 10.5 bis Le comptoir en onglets (30/12/2026, demandé par l'auteur, réalisé)

- Rendre, conseils, rang : un sujet par onglet, une fenêtre qui ne change pas de taille.
- Les conseils de Lysette disent où chercher, quand, et de quoi se méfier.

### 10.5 ter Contrats à condition (29/12/2026, demandé par l'auteur, réalisé)

- Une chasse sur deux porte au bas du papier une condition facultative, avec la mauvaise raison de celui qui paie (« En trois tours. J'ai une tarte au four. »). Dix conditions, dans `Data/Clauses`, à deux phrases chacune.
- Elle se tient en un seul combat contre la bonne bête et se retente autant qu'on veut : la rater ne coûte rien. Tenue, elle ajoute 30 à 100 % à la prime.
- On la voit en petit à côté de la quête suivie, dorée une fois tenue.

### 10.6 Quêtes ratées et mensonges (23/12/2026, réalisé)

- **Le monde n'attend pas.** Le groupe qui prend un papier part pour de bon. S'il échoue, il rentre amoindri, ou pas du tout, et le papier revient au tableau taché, annoté d'une autre main, avec une prime relevée (l'ancienne est barrée).
- Même sort pour le héros : tomber face à la cible d'une quête, ou renoncer après l'avoir commencée, marque son papier.
- **Certains auteurs mentent** (ou comptent mal) : une fois le compte annoncé atteint, on découvre la vérité, et la prime monte d'autant. Quatre quêtes : les gobelins, le voleur du lavoir, les chacals, les serpents.
- **Trente-huit quêtes écrites à la main**, avec la voix de chacun, ses fautes, et sa réponse quand on lui rend service (`Thanks`). Ton : humour sec, tendresse cachée. Les fautes des papiers sont **voulues** : ne pas les corriger.
- **Carnet de quêtes** (touche J) : les papiers arrachés, tels quels, et l'avancée comptée en bâtons.
- Règles : `QuestFates` et `Guild` ; textes : `Data/Quests/`.

### 10.7 Les mains du héros (23/12/2026, réalisé)

Elles gardent les traces de ce qu'il vit : cicatrices après les défaites, suie de la forge, bandages après un soin. La suie part à l'auberge. Visibles au tableau et dans les gestes. Règles : `HandMarks`.

### 10.8 Début de partie : l'histoire, puis le miroir (24/12/2026, demandé par l'auteur, réalisé)

L'univers et l'histoire du héros sont dans `Docs/lore.md`.

- **Nouvelle partie → introduction dessinée → création du personnage → centre de formation.** Une partie reprise va droit au monde.
- **Introduction** : quatre planches de BD, dix cases, moins d'une minute (encre et lavis du 24/12/2026, style choisi par l'auteur ; voir `lore.md` § 7). Elle avance seule ; clic ou Espace : la suite ;
  Échap gardée appuyée : passer. Tout est dans `Data/Story/prologue.tres` (dessin, texte, place de la case, mouvement, lueur) :
  ajouter une planche ne demande pas de code, et `StoryPlayer` pourra raconter d'autres moments de l'histoire.
- **Création** : un seul écran, tout est visible d'un coup, on peut commencer sans rien toucher. Nom, corps « type 1 » ou « type 2 »
  (sans autre mot), taille, corpulence, muscles, trois visages, peau, yeux, coiffure et couleur, pilosité, cicatrice, « au hasard ».
  Tous les choix vont aux deux corps ; le hasard ne met de barbe qu'au type 1. Le visage se rapproche quand on s'en occupe.
- **Apparence seulement** : aucun choix ne change les caractéristiques.
- Les choix sont dans `Data/Heroes/looks.tres`. Les deux modèles (`heros_1.glb`, `heros_2.glb`) contiennent toutes les pièces ; les
  curseurs dosent des formes fabriquées par `generer_personnages.py` (`HERO_SHAPES`). À l'import, ni niveaux de détail ni tangentes :
  les versions allégées se trouent quand une forme est dosée.
- L'apparence est dans la sauvegarde (`HeroLook`), visible par l'autre joueur, et le portrait est une photo de face du modèle, avec
  ce qu'il porte, refaite quand son équipement change (jamais une image dessinée).
  Une ancienne sauvegarde garde le héros d'origine.

### 10.9 La famille et le maire (24/12/2026, demandé par l'auteur, réalisé)

- Fiches : `Data/Villagers/garin.tres`, `ysane.tres`, `firmin.tres`. `IsKin` : l'habitant prend la peau du héros. `Home` : sa maison.
- Un lieu du village dont le marqueur porte la métadonnée `yaw` (`gate`, `family`, `bench`, `belfry`) est un poste précis : on s'y
  tient sans décalage, tourné dans cette direction.
- **La maison familiale** : le lit du héros y est gratuit, à toute heure (30/12/2026, demandé par l'auteur). La soupe d'Ysane rend les PV jusqu'à la moitié, jamais plus. L'auberge garde son métier : un lit
  partout ailleurs, et des repas qui rendent plus fort. Règles : `FamilyHome` (`Trade.cs`). La marmite reste tiède quand Ysane dort ; la
  guilde de la capitale loue ses lits, les autres guildes indiquent l'auberge (29/12/2026).

### 10.10 Épreuves de rang (26/12/2026, validé par l'auteur, réalisé ; textes et examinateurs provisoires)

- Les points de rang et **cinq quêtes de son rang au moins** (30/12/2026, demandé par l'auteur) ouvrent la porte, l'épreuve la fait passer. Une épreuve perdue se retente quand on veut.
- E : duel contre Hilda. D : un hobgobelin, seul. C : le Puits des Fileuses, seul. B : duel contre Ludmilla. A : les Forges
  d'en bas, seul. S : le chevalier de la mort, seul.

### 10.11 Histoires à étapes (26/12/2026, validé par l'auteur, réalisé ; scénarios provisoires)

- Une histoire se confie de vive voix : un voisin glisse à qui parler, puis un sujet s'ajoute à la conversation. Aucune
  bannière. Le carnet (page « Histoires ») note chaque choix, la carte montre où aller.
- Un choix ne se reprend pas. Il ouvre ou ferme ceux d'après, et laisse une trace : des phrases d'habitants, un lieu qui a
  changé, l'estime du village, parfois un avantage pour de bon.
- On ne peut jamais rester bloqué : chaque étape a au moins un choix gratuit. Tous les chemins sont rejoués par les contrôles.
- Les histoires appartiennent au monde : chez un ami, ce sont les siennes, et le visiteur ne les joue pas encore.
- Trois pour commencer (`Data/Story/`) : l'impôt sur la pluie (rang F), Cinq tasses (rang E), la galerie qui frappe (rang E,
  Combegrise). Résumés dans `lore.md` §9 bis.

### 10.11 bis Enquêtes et enchères (31/12/2026, demandé par l'auteur, réalisé ; scénarios provisoires)

- **Une enquête** se prend au tableau de la guilde. Le client explique, puis on suit les pistes dans l'ordre qu'on veut : des gens à
  interroger, un endroit à regarder. Certaines en ouvrent d'autres. À partir de trois, on peut nommer quelqu'un, et seulement ceux
  dont on a appris quelque chose. **On a le droit de se tromper** : la prime tombe, l'estime baisse, et la victime s'en souvient.
  On peut toujours avouer qu'on ne sait pas. La meilleure fin n'est jamais un simple nom.
- **Un autre preneur** : dix contrats peuvent se rendre à quelqu'un d'autre, au comptoir. Payé plus cher, il coûte l'estime du
  village ; payé moins, il la gagne. Le mot de remerciement dit ce que ça a changé.
- **Rythme corrigé** : la Carrière, le Puits et la Garnison descendent d'un niveau (5, 8 et 11). Le deuxième donjon arrivait vers la
  sixième heure ; il arrive vers la quatrième. Ces heures sont **calculées** (vraies données, durées tirées des journaux de
  partie), pas jouées. Point faible restant : du niveau 4 au niveau 5, près de deux heures.
- Les textes s'écrivent dans `Tools/generer_enquetes.py`, qui produit les fichiers de `Data/Story`.

### 10.11 ter Le chapitre 1 (01/01/2027, trame de l'auteur, réalisé)

Récit et textes : `lore.md` §1. Ce que ça change dans les règles :

- **La mort** : pendant **trois jours du monde** après la formation (une heure de jeu, moins si l'on dort), un rôdeur payé par Hilda ramène
  le héros à l'infirmerie, sans choix ni frais (PV 40 %, endurance 25 %, expérience du combat perdue ; `Watcher`). Ensuite, la première mort remplace Hilda (autre modèle en
  miroir, cour inversée, autres conseils), et chaque mort suivante remplace un habitant secondaire. Rien ne l'annonce. Qui n'est jamais
  mort le fait en remontant de la Carrière vidée, et garde tout son butin.
- **L'ordre** : un seul par partie, une seule branche. Il faut **une carte de cette branche au niveau 3**. Huit branches : épée, hache,
  lance, bouclier, arc et dague chez les chevaliers ; bâton et grimoire chez les mages.
- **Les épreuves** : un combat gagné à l'arme de la branche, dans chacun des trois donjons, avec sa condition (rappelée en haut de
  l'écran pendant le combat) et contre des ennemis assez forts (niveau 5, 9 et 13). On peut réessayer autant qu'on veut.

| Branche | Carrière | Puits | Garnison |
|---|---|---|---|
| Épée | une parade | 4 tours | un coup préparé |
| Hache | 4 tours | sans parer | un coup préparé |
| Lance | sans frapper au contact | sans reculer | un coup préparé |
| Bouclier | se protéger deux fois | sans reculer | deux parades |
| Arc | sans frapper au contact | 4 tours | sans être touché |
| Dague | 4 tours | sans objet | deux parades |
| Bâton | sans frapper au contact | sans objet | sans être touché |
| Grimoire | sans frapper au contact | une seule attaque, répétée | sans parer |

- **La fin** : la bibliothèque du roi, ouverte aux membres d'un ordre seulement. Puis le jeu continue.
- Les textes s'écrivent dans `Tools/generer_enquetes.py` ; le dessin du livre dans `Tools/dessin_reflet/`.

### 10.12 Trophées à la maison (26/12/2026, validé par l'auteur, réalisé)

- La tête des grandes bêtes vaincues va au mur chez les parents (six places, les plus belles), et un souvenir de chaque
  donjon vidé sur l'étagère. Rien à ramasser : on les trouve en rentrant.

### 10.13 L'expédition, essai de la boucle de jeu (30/12/2026, demandé par l'auteur ; un seul donjon)

**Pourquoi.** L'auteur : la boucle de jeu est ce qui compte le plus. À garder de Satisfactory : ce qu'on débloque fait tout
repenser ; de Hunt : Showdown : on a envie d'y retourner malgré la perte. À éviter : l'accumulation d'objets et de mécaniques
sans but (No Man's Sky), et « nouvelle zone, nouvelle ressource, même chose » (Enshrouded). Essai sur les **Caves du
Vieux-Moulin** seulement. Critère : après cinq sorties, l'auteur en veut-il une sixième ? Sinon on change, sans l'étendre.

- **S'enfoncer ou remonter.** Sous la salle de Grand-Panse, une trappe mène à cinq étages de deux salles, aux murs différents à
  chaque sortie. Au bout de chacun : remonter, ou choisir entre deux passages, chacun avec son danger et ce qui le paie :
  là où ça grouille (plus de monde, deux fois plus de pièces), dans le noir (chance de pièce rare), les pieds dans l'eau
  (trois fois plus de trouvailles). Une fois la trappe connue, on y descend
  directement depuis le porche, qui affiche le record.
- **Y arriver sans battre Grand-Panse** (l'auteur y est tombé au niveau 2, sans jamais voir la trappe) : la seconde route des
  Caves cache toujours la fissure, gardée. De là, on se glisse jusqu'à la trappe dans le dos du maître.
- **Chaque étage a deux routes** : la première salle, ou celle d'à côté, avec un coffre (étages impairs) ou les braises (pairs).
- **Ce qu'on risque.** Rien n'est acquis avant d'être remonté. Tombé, on laisse en bas la moitié des trouvailles et des pièces
  de cette sortie, et les cartes trouvées ; jamais l'équipement, les pièces rares, les objets d'une histoire, ni ce qu'on
  avait en entrant.
- **Partout ailleurs aussi, le butin d'un donjon est provisoire (31/12/2026, demandé par l'auteur)** : il est à soi en ressortant, ou en battant le
  maître. On peut sortir dormir ou se soigner, mais un donjon non fini se repeuple vite : revenir, c'est presque tout refaire.
- **Le sac attend où l'on est tombé** : à la sortie suivante, on peut aller le reprendre, une seule fois ; une nouvelle chute le
  remplace. Repris, il est de nouveau en jeu. C'est la première raison d'y retourner.
- **Une carte trouvée se joue tout de suite**, en plus du deck, jusqu'à la fin de la sortie ; on ne l'apprend qu'en remontant.
- **Prochain but** : de retour à l'air libre, on dit à quoi sert ce qu'on rapporte, par la pièce d'équipement la plus proche
  d'être faite et ce qu'il y manque.
- **Ce qui change la partie.** Aux étages 3 et 5, un gardien ; dans son coffre, une carte à choisir parmi deux. Quatre en tout,
  autour d'une idée : **faire venir l'ennemi à soi** au lieu d'aller le frapper (crochet, colle, dos au mur, farine qui
  explose). La colle brûle, le crochet amène sur la garde : elles se préparent l'une l'autre, seul ou à deux.
- **Ce que ça ouvre.** Remonté de l'étage 3 pour la première fois, on rapporte un plan : la Carrière éteinte est sur la carte.
- **À deux.** L'ami suit d'étage en étage sans rien demander et remonte avec les mêmes cartes. Dans cet essai, il garde sa part
  s'il tombe.
- **Limites connues.** Quitter le jeu en bas garde les objets (pas les cartes). La durée (visée : 20 à 30 minutes) et l'envie
  de recommencer ne se mesurent qu'en jouant ; la difficulté a été mesurée combat par combat, à pleine santé
  (`--balance=dungeon --only=moulin_1` à `moulin_5`) : l'étage 1 convient au niveau 4, l'étage 5 au niveau 7 ou 8.
- **Les cinq autres donjons** (31/12/2026) : trois étages chacun, un gardien au dernier, deux cartes propres au lieu. Chacun a son
  passage à lui, avec sa règle de combat : étais qui cèdent (Carrière), toiles qui retiennent et brûlent (Puits), relève bien
  entraînée (Garnison), péage à payer (Citerne), pluie de braises (Forges). La fissure qui évite le maître n'existe qu'au
  Vieux-Moulin.

## 11. PNJ

- Approche hybride :
  - Dialogues importants et quêtes : écrits à la main.
  - Discussions libres : petit modèle d'IA local et optionnel (1 à 3 milliards de paramètres, via llama.cpp, plugin possible : NobodyWho), alimenté par l'état du PNJ (humeur, ce qu'il sait, réputation et rang du joueur).
  - Routines : emplois du temps et IA classique, pas de modèle de langage.
- Les aventuriers PNJ sont un cas particulier : ils ont un niveau, un deck et une progression, simulés par le serveur.

### 11.1 Villes et hameaux visitables (décidé le 16/12/2026)

Les lieux habités ne sont plus une simple interface : on y entre et on s'y promène.

- **Scène à part**, chargée en entrant dans le village, et sans dalles : déplacement libre (clavier, ou clic au sol avec un maillage de navigation).
- **Interactions dans le monde** : « E : parler » aux habitants, tableau de la guilde à lire sur le mur, étal du marchand, lit de l'auberge, maître d'entraînement. Les menus actuels restent, mais on les ouvre depuis un objet ou un personnage.
- Les **emplois du temps** des habitants (déjà simulés) deviennent visibles : ils marchent entre l'auberge, le marché, le puits et leur maison, et dorment la nuit.
- **Ordre** : d'abord un seul hameau très soigné (le Hameau de la Croisée), avec les modèles low poly originaux du projet. On généralise ensuite.
- **Première version (17/12/2026), choix de Claude** :
  - La scène `Scenes/Town/Hamlet.tscn` est posée à l'endroit du village, le monde étant masqué (comme pour un combat) : rien n'est déchargé. Le monde est figé pendant la visite ; l'heure et les habitants continuent.
  - On y entre en arrivant sur la place du village (clic sur le village) ; on en sort par le porche au sud (E).
  - Déplacement : ZQSD, ou clic au sol (chemin calculé autour des bâtiments, grille de 30 cm, logique pure `TownNavigator`). Pas de maillage de navigation Godot : inutile à cette taille, et testable sans moteur.
  - Interactions (E, ou clic dessus) : porte du hall de la guilde, étal du marchand, mannequin d'entraînement, habitants (réplique selon le contexte). La touche E ne tourne plus la caméra dans le hameau.
  - Les habitants suivent leur emploi du temps à pied et rentrent chez eux (trois maisons) ; la nuit, le hameau se vide.
  - Modèles : bâtiments low poly générés par `Tools/blender/generer_decor.py` (en attendant ceux de l'auteur).
  - **Révision du 23/12/2026** : le hameau fait partie du monde, sans changement de scène ni masquage ; on y entre et on en sort en marchant. Allée centrale pavée et dégagée, étals le long de l'allée, maisons en rues serrées.
  - Intérieurs : le hall de la guilde (§10.5), et la taverne du village, qui sert d'auberge (§10.5.1). La guilde a son propre bâtiment, en pierre, à son emblème.
  - **Les maisons** (25/12/2026) : on entre dans les neuf maisons habitées des deux hameaux, et dans onze logis de la capitale. Une scène par maison
    (`Scenes/Town/Houses/`, vue `HouseView`), listée dans la ressource du village ; la `Home` d'un habitant est la porte de la sienne.
    - Une seule pièce, regardée comme une maison de poupée : pas de plafond, et les murs côté caméra s'effacent.
    - Chacune est meublée selon celui qui y vit, avec deux objets à regarder de près.
    - Emploi du temps : `home`, il est chez lui et on peut lui parler ; `bed`, il dort dans son lit.
    - Le jour, rien n'est fermé à clé, même en l'absence des gens. La nuit, on frappe pour rien, et un visiteur attardé est prié de partir.
    - Modèles : `Tools/blender/generer_maison.py`. La coque change selon le lieu : pans de bois, pierre, lambris, ou damier au quartier haut.
    - En ville, certains travaillent la nuit (gardes, allumeur de lampes) et dorment le jour. Un contrôle vérifie que chaque maison
      a tout de même une heure où l'on peut y rendre visite à quelqu'un d'éveillé. Les gardes se relaient donc : une seule personne à certaines heures.
    - Les autres façades de la capitale restent fermées, le château aussi.
  - À deux, on se voit dans le hameau, le hall et la taverne ; pendant qu'un joueur visite, les monstres continuent de vivre autour de l'autre (25/12/2026).

### 11.1 bis Des enseignes qu'on lit de loin (30/12/2026, demandé par l'auteur, réalisé)

- Chaque établissement a la sienne, en fer forgé, avec un blason qui luit de nuit : chope, hexagone de la guilde, enclume, bourse, fer à cheval, bouclier fendu, hache, bobine, fiole, feuille. Jamais de croix ni de signe religieux.
- La taverne du premier hameau est sur la place, visible dès l'entrée. Modèles et pose : `Tools/blender/generer_enseignes.py`.

- **Pas d'horloge au village (30/12/2026, demandé par l'auteur, réalisé)** : c'est un luxe. Le hameau a une cloche à découvert, sonnée à la main (deux coups pour les repas, trois pour un danger). La seule horloge du monde est au-dessus de la porte du château, à la capitale ; son unique aiguille donne la vraie heure.

### 11.2 Combegrise, village de mineurs (24/12/2026, demandé par l'auteur, réalisé ; nom provisoire)

- Au sud du premier village : chevalement, haut fourneau, entrée de mine. Il a ses habitants, sa guilde, sa taverne (La Lampe Basse) et ses dix quêtes. On s'y méfie des étrangers : la réputation y commence plus bas.
- **Prix locaux** : tout n'y vaut pas le même prix qu'ailleurs. Transporter des marchandises entre villages a un sens.
- Un village de plus = une ressource dans `Data/Villages/`, une scène dans `Scenes/Town/`, une ligne dans `World.tscn`.

### 11.3 Le monde se souvient (24/12/2026, demandé par l'auteur, réalisé)

- Alpha vaincus, défaites, quêtes finies ou abandonnées, première visite… : c'est noté. Chaque habitant en parle **une fois**, pendant quelques jours, en commençant par le plus marquant. Le barde chante la dernière grande victoire. Répliques : `Data/town_talk.tres`.

### 11.4 Un monde qui se règle seul (24/12/2026, demandé par l'auteur, réalisé)

Le monde avance par quarts de journée, que le héros regarde ou non. Tout est dans `Source/Isekai.Simulation/Living/` ; les réglages sont dans `Data/living_world.tres`.

- **Populations** : chaque territoire se peuple tout seul, jusqu'à deux fois ce qu'il nourrit. Trop nombreux, les monstres sortent et attaquent le voisin. Ni les aventuriers ni les autres monstres ne descendent sous **deux survivants**. Le héros, lui, peut tuer le dernier : deux nouveaux venus reprennent alors le territoire un ou deux jours plus tard. Les grands solitaires reviennent seuls, plus lentement.
- **Alphas** : un par territoire. Le devient celui qui bat une espèce de plus haut niveau, ou un groupe d'aventuriers. Dans ce second cas il porte **une arme des vaincus**, visible sur lui : en l'abattant, on la récupère, et au comptoir de la guilde on choisit de la garder ou de la rendre. Un alpha tombe avec les siens quand ils perdent une querelle, sauf s'il porte une arme : elle attend quelqu'un.
- **Marché** : chaque village a ses stocks et ses prix. Artisans et habitants consomment, les aventuriers vendent leur butin et achètent du matériel, les marchands ambulants transportent. Un prix bouge à chaque pièce achetée ou vendue, et l'écart entre achat et vente empêche de gagner de l'argent sur place.
- **Annonces nées du monde** : trop de monstres, alpha, pénurie d'un artisan, bandits, escorte. Seules les six plus graves sont au tableau, deux au plus de la même sorte. Le reste se raconte à la taverne ou au comptoir. Rien ne surgit en exploration.
- **Le contrôle global** : si le héros ne prend pas une annonce, d'autres s'en chargent au bout d'un jour. Plus le monde penche, plus il part de groupes. Ils peuvent échouer, et parfois ne pas revenir.
- **Mesurer** : `--balance=world` fait vivre le monde 400 jours sans personne. Mesure du 24/12/2026 : environ 200 monstres du début à la fin, une dizaine d'alphas pour 59 territoires, prix moyen entre ×1,05 et ×1,14 du prix normal.
- **Plus tard** : guilde marchande.

### 11.4 bis Des aventuriers qui ont un sac et une bourse (30/12/2026, demandé par l'auteur, réalisé)

- Chaque groupe porte ce qu'il a vraiment ramassé, jusqu'à 40 pièces, et l'argent qu'il a vraiment gagné. Rien ne sort de nulle part.
- **Ils vendent au prix du jour**, ce qui le fait baisser. Sous 60 % du prix habituel, ils gardent pour la ville d'après : le marché ne s'effondre pas.
- Ils s'équipent à l'étal avec leur bourse, sans la vider, et revendent leur pièce la plus modeste. Règles : `PartyPack`, `Market`.
- **Racheter** : ce que le héros a vendu a son propre onglet chez le marchand.

### 11.5 Marchands ambulants, bandits et escortes (24/12/2026, demandé par l'auteur, réalisé)

- **Maude Treize-Essieux et Anselme** vont d'un village à l'autre en carriole. On peut les arrêter, acheter, vendre et demander où tel objet se vend bien.
- **Bandits** : un repaire s'installe parfois près de la route. Il grossit, attaque les carrioles et entasse ce qu'il vole. Il se visite : salles, sentinelles, chef, coffre. Le vider rend la route sûre pour un temps.
- **Maraudeurs** (niveau 2, 26/12/2026) : des paysans qui ont mal tourné. Ils montent la garde des premiers repaires et accompagnent les embuscades tant que le héros est sous le niveau 4.
- **Escorte** (rang moyen) : à cheval, on suit la carriole ; sans monture, on peut monter à côté du marchand. S'éloigner donne d'abord un avertissement, puis un délai pour revenir, puis l'échec.

### 11.6 Poids, dépeçage et montures (24/12/2026, demandé par l'auteur, réalisé)

- **Poids** : 30 kg, plus 1,5 kg par niveau. Au-delà de 70 % on ralentit, au-delà de 120 % on ne sprinte plus, au double on ne bouge plus. On peut toujours poser des choses.
- **Gestes de métier (28/12/2026)** : chaque récolte a le sien (`Gesture` dans `Data/Gathering/`) : fendre, piocher, cueillir debout, un genou au sol, dépecer au couteau. Le héros s'approche d'abord à la bonne distance. Une sonde mesure que l'outil frappe du tranchant.
- **Dépeçage** : une grosse bête laisse une carcasse. On la débite sur place en quartiers de 15 kg, à démonter soi-même au niveau 3 du métier, ou à confier au dépeceur de la guilde.
- **Le dépeceur de la guilde (28/12/2026, demandé par l'auteur, réalisé)** : chaque hall a sa salle de dépeçage, derrière une porte à côté de la cheminée. Les bêtes de plus de 100 kg ne se débitent que là : on les marque, la charrette de la guilde les emporte, et la première attend sur la table. Deux choix : garder les parties de valeur (la guilde en prend une sur cinq) ou tout lui vendre (moins un cinquième). Ursule à La Croisée, Tancrède à Combegrise, maître Ansgar à Hautegarde, seul à ouvrir les noyaux.
- **Cheval** : il s'achète à l'écurie, porte 60 kg dans ses sacoches, marche plus vite et sprinte plus longtemps. Touche H pour monter ou descendre.

### 11.6 bis Le bivouac (29/12/2026, demandé par l'auteur, réalisé)

- Au feu de camp : quoi manger (un clic change), et entretenir ce qui est le plus usé, **tout de suite au clic**, une chose par soirée (30/12/2026 : le bouton semblait ne rien faire). Puis on dort jusqu'au matin.
- Nourri, on retrouve tous ses PV et l'endurance du plat ; le ventre vide, 60 % de ce qui manque. L'entretien rend un quart de la solidité, jamais au-dessus des trois quarts.
- Le risque d'être réveillé vient de l'éloignement du village (30 % au plus) et des bêtes proches (20 % chacune), 60 % en tout. Une phrase le dit avant de dormir. Réveillé, on n'a repris que la moitié, il est deux heures du matin, et la bête frappe la première.

### 11.6 ter Une nuit dans un lit (30/12/2026, demandé par l'auteur, réalisé)

- On dort quand on veut, chez soi comme à l'auberge. L'écran s'assombrit, le ciel tourne, puis le matin raconte en quelques lignes ce que le monde a fait : prix, aventuriers, bêtes, annonces.
- Le monde a vraiment vécu ces heures : ce ne sont pas des phrases tirées au sort.

### 11.7 Le temps passe quand on n'est pas là (24/12/2026, validé par l'auteur, réalisé)

- **Un jour du monde pour huit heures réelles, trois jours au plus.** Une pause ne change rien, et quitter le jeu n'est pas un moyen de regarnir les étals. Des jours entiers : on revient à l'heure où l'on est parti.
- **Le héros ne perd rien** : repas, bandage et carcasses l'attendent, le marchand à escorter aussi. L'alpha et le repaire de ses quêtes ne bougent pas.
- **Ailleurs, la vie continue** : populations, prix, marchands, autres aventuriers. Une annonce qu'il n'avait pas prise a pu trouver preneur.
- **On l'apprend sur l'écran de chargement** : « TROIS JOURS ONT PASSÉ », une ligne par jour, une touche pour passer. Le reste se raconte à la taverne.
- Règle : `World/WorldCatchUp.cs`. Phrases des jours calmes : `Data/loading_lines.tres`.

### 11.8 Rencontres de voyage (25/12/2026, validé par l'auteur, réalisé)

Six petites scènes sans combat, posées dans le monde selon l'heure et l'endroit : la carriole embourbée et le courrier au bord des
routes, le campement vide, la silhouette « pas du tout perdue », la cueillette de l'aube et le guetteur d'étoiles dans les clairières.
On les voit de loin et rien n'oblige à s'arrêter. Une chance sur deux par quart de journée, et la même ne revient pas avant six jours.
Fiches dans `Data/Encounters/` (l'auteur peut en ajouter sans code), règles dans `Encounters`.

### 11.8 bis Des pistes à suivre (30/12/2026, demandé par l'auteur, réalisé)

Le journal de l'auteur montrait des trous de cinq à huit minutes. Après environ deux minutes de marche sans rien, une piste s'offre, plutôt
devant soi, jamais sous les yeux : des **pas** jusqu'à une cachette, une **terre piétinée** jusqu'à une bagarre, une **fumée** au loin, des
**affaires semées** jusqu'à quelqu'un d'embêté. Rien ne l'annonce, rien ne la compte ; à seize dalles, elle est froide. Fiches dans
`Data/Encounters/` (case `OnTrail`), règles dans `Trails`.

### 11.9 Hautegarde, la capitale, et sa route (25/12/2026, demandé par l'auteur, réalisé ; tous les noms sont provisoires)

- **La ville** : ronde, murée, 180 m de large (un hameau en fait 48 : quatorze fois sa surface). La grand-place et sa fontaine au centre, le marché et l'auberge des Trois Lanternes autour, le grand hall de la guilde, le quartier haut et la tour des arcanes au nord, les métiers à l'est (grande forge, fonderie, entrepôts, scierie), les habitations à l'ouest et au sud, la caserne et l'écurie près de la porte.
- **Le château** se voit de partout et reste fermé : deux gardes royaux le disent, chacun à sa façon.
- **Une seule porte**, tenue jour et nuit. Vingt-sept habitants ont leurs horaires, dix annonces sont propres à la ville (rangs 1 à 5).
- **Les noyaux ne s'ouvrent que là** : le maître dépeceur y a sa salle, pour extraire, vendre et graver. C'est la raison de faire le voyage.
- **La route** part de Combegrise : environ 570 m de plus, toujours praticable, à travers trois mauvais coins, « Le Bois qui Grince », « Les Dents Cassées » et « Les Landes Creuses ». Leurs bêtes ont un ou deux niveaux de plus et leurs repaires sont plus nombreux. Un écriteau à chaque bout prévient ; rien ne surgit à l'écran.
- La ville s'aperçoit au-dessus de la brume avant ses portes, et ses abords sont déboisés pour qu'on voie la muraille. Les colporteurs n'y vont pas.
- Données : `Data/Villages/capital.tres`, `Data/Villagers/Capital/`, `Data/Perils/` ; tracé des rues dans `VillagePlan`, modèles et scène par `Tools/blender/generer_capitale.py` et `batir_capitale.py`.

### 11.10 Compagnies qui comptent (25/12/2026, demandé par l'auteur, réalisé)

- Le carnet (J) a deux pages : **Quêtes** et **Rencontres**. La seconde ne montre que les compagnies dont le lien n'est plus neutre : alliées, amies, fâchées, et celles de ces compagnies qui sont tombées. Chacune a son blason, tiré de son nom.
- **Ce qui rapproche** : rejoindre leur combat et gagner (+8), gagner avec leur aide (+4), panser leurs blessés (+3). **Ce qui éloigne** : un des leurs qui meurt à nos côtés (−6), fuir un combat qu'on avait rejoint (−12). Fuir son propre combat ne fâche personne.
- Amis à 10, alliés à 30, fâchés à −10. Le lien reste, alors que l'humeur du moment s'efface en quelques jours ; les deux s'additionnent quand une compagnie décide d'aider ou d'ouvrir son combat.
- **Effets** : des alliés aident plus souvent et voyagent à moitié prix ; des gens fâchés aident à contrecœur et refusent de voyager.
- Chaque compagnie garde cinq souvenirs partagés. Règles dans `Companies`, page dans `CompaniesPage`.

### 11.11 Un village qui change grâce au héros (26/12/2026, validé par l'auteur, réalisé ; noms et textes provisoires)

- La Croisée a **quatre chantiers** : la place fleurie, le troisième étal, la grande digue, la maison brûlée (après l'étal).
- On en parle avec Firmin, qui tient le cahier, ou sur place. On donne du cuivre et des matériaux, en autant de fois qu'on veut.
  Chaque quête rendue au village avance aussi l'ouvrage choisi : sept quêtes suffisent à en bâtir un sans rien payer.
- Tout réuni, le chantier dure un à quatre jours. **Trois états visibles** : l'abandon, le chantier, l'ouvrage fini.
- Chacun change la vie : un banc où souffler, une fermière (Aubrée) et ses marchandises, un potager où se servir une fois par jour,
  une maison qui se rallume et un panier sur le seuil. Les gens en parlent ; aucune bannière ne l'annonce.
- **Combegrise a les siens (27/12/2026, validé par l'auteur, réalisé)** : la cloche, le treuil neuf (du minerai chaque jour), le bain
  des mineurs (du repos), le jardin sous verre (des herbes, après le treuil). C'est Dorn qui tient les comptes, en tas de cailloux.
- Données : `Data/Works/*.tres`, décors dans `Scenes/Town/Living/`.

### 11.12 Fêtes de saison (26/12/2026, validé par l'auteur, réalisé ; noms et textes provisoires)

- À La Croisée, une par saison, le quatrième jour, de 10 h à 23 h : fête des Rubans, nuit du Grand Feu, fête des Gerbes, veillée des Neiges.
  Les habitants l'annoncent les jours d'avant. Ceux qui travaillent rejoignent la place à 17 h.
- Sur place : un joueur de luth, une marchande de passage et ses raretés, deux plats qu'on ne mange que ce jour-là,
  et un **jeu d'adresse** (cinq lancers, trois essais) contre le meilleur du village, avec un prix.
- Rien n'est perdu si on la manque : elle revient l'année suivante.
- **Combegrise fête deux jours plus tard** (27/12/2026, validé par l'auteur, réalisé) : la marchande et le luth ont fait la route.
  La Remontée, le Jour sans pioche, la Grande Pesée, la nuit des Lampes, autour de l'arbre où chacun accroche la sienne.
- Données : `Data/Festivals/*.tres` ; le jour est dans le village (`FeastDay`).

### 11.13 Pêche (27/12/2026, demandée puis refondue par l'auteur, réalisée ; noms et textes provisoires)

- Un bon coin se voit de loin : des ronds dans l'eau, un poisson qui saute. Des ronds **dorés** : un poisson rare vit là, toujours au même endroit.
- **Il faut une canne et un appât.** Les vers de terre se ramassent dans la terre grasse (trois à cinq d'un coup), un par lancer.
  D'autres appâts viendront avec les cultures de la maison (demande de l'auteur).
- **Trois cannes** : calumet (deux bûches et du vacoa, ou au marché), tamarin, moulinet. Une bonne canne élargit la zone à viser.
  Elles s'usent à chaque lancer, un peu plus à chaque raté ; usées, la zone rétrécit. Elles se réparent comme les armes.
- **Le geste** : ferrer quand le bouchon plonge, puis l'anneau des coups dynamiques, en petit. Chaque réussite remplit la barre, un geste
  parfait compte double. La barre est plus longue pour une grosse bête. Au troisième raté, le fil casse et la canne souffre.
- Les options « gestes automatiques » et « fenêtres larges » du combat valent aussi ici.
- **Treize poissons** selon l'heure, la saison, la pluie, le lieu et la distance du départ. Près de la maison, des poissons faciles et
  parfois une bouche-ronde dorée ; au loin, la grosse loche et la légine demandent une main très sûre, ou une bonne canne.
- Aucune fenêtre : tout se passe dans le monde, et marcher suffit à renoncer. Un coin se vide après quatre prises, puis se repeuple.
- Règles dans `Fishing`, `FishingLine` et `FishingRod`, données dans `Data/Fish/*.tres` ; appâts et cannes sont des objets (`IsBait`, `RodReach`).

### 11.14 Villages à relever (27/12/2026, demandés par l'auteur, réalisés ; noms et textes provisoires, aucun lore)

- **Trois villages presque morts**, loin les uns des autres : Les Essarts (bois), Valronce (vergers), Hauteclame (pierre, le plus loin).
  Deux habitants y restent, et une porte sortie de ses gonds où sont cloués des papiers.
- **Neuf lieux chacun**. Devant chaque ruine, on lit ce qu'il faut : des matériaux, une chasse, ou les deux. On apporte en plusieurs fois.
  **Depuis le 28/12/2026** : un seul geste dépose tout ce que le sac a d'utile, pour tous les lieux, même ceux qui attendent leur tour. Les bêtes abattues
  comptent même si la demande n'a pas encore été lue.
  Plusieurs demandes sont ouvertes à la fois ; l'ordre est au joueur, sauf la tour et la guilde, à la fin.
- **Relevé tout de suite**, sous les yeux : le lieu est rebâti, quelqu'un revient y vivre, et rend service (forge, chambre, étal, don du jour).
- **Cinq étapes** : désert, quelques feux, hameau, village, bourg. Les couleurs, la musique, les passants, les lampes, les maisons suivent.
  À la dernière, la guilde ouvre un comptoir et le village a son tableau.
- **Aucune contrainte** (demande de l'auteur) : rien à escorter ni à défendre, rien ne se dégrade en son absence.
- La cause des ruines n'est dite nulle part : elle attend la trame de l'auteur. Ceux qui sont morts ne reviennent pas.
- L'architecture est médiévale, propre à chaque lieu ; seules les plantes viennent de La Réunion.
- **Reliés au monde (27/12/2026, réalisé)** : un village relevé ouvre ses routes. Les colporteurs y passent, ses produits (vanille,
  letchis, pierre taillée) arrivent à La Croisée, et il a sa fête.
- Règles dans `VillageRevival` et `VillageWorks`. Textes et chiffres dans `Tools/villages_morts_textes.py`, posés par `Tools/generer_villages_morts.py`.

### 11.15 La carriole (27/12/2026, validée par l'auteur, réalisée ; noms et textes provisoires)

- Dès qu'un village relevé redevient un hameau, une carriole s'arrête dans tous les villages vivants. On ne va que là où l'on est déjà allé.
- De 6 h à 21 h. 4 cuivre, plus 1 par 45 mètres ; le voyage prend du temps dans le monde. Rien n'attaque en chemin : les dangers sont pour les escortes.
- Une cochère à chaque arrêt : six cousines, toutes appelées Sidonie.
- Règles : `Coach`.

### 11.16 Souvenirs et services (27/12/2026, validés par l'auteur, réalisés ; textes provisoires)

- Les habitants revenus se souviennent de ce que le héros a relevé, et en parlent à leur façon, sans se répéter chaque jour.
- **Six suites de services**, deux par village : Ulric, Clarisse, Nine, Faustin, Blaise, Côme. Des choses à trouver ou une chasse ; la suite se raconte le lendemain.
- Rien d'urgent, rien qu'on puisse rater, rien qui touche à la trame. La fin change quelque chose de petit : une chambre gardée, un mot, un cadeau.
- Règles : `Favours`.

### 11.17 Collection (27/12/2026, validée par l'auteur, réalisée ; textes provisoires)

- Touche B, l'ancien bestiaire, avec trois onglets : bêtes, poissons, plantes et pierres. **Quinze pages**, qui se remplissent en jouant.
- On y lit sa plus belle prise et des indices pour trouver le reste : saison, heure, distance, lieu.
- **Une page pleine se montre à Ysane**, la mère du héros, qui les dessine : de l'argent et un objet utile, une fois par page.
- Rien ne surgit à l'écran : c'est écrit sur la page. Les bandits n'ont pas de page, on ne collectionne pas les gens.
- Une ancienne partie retrouve ses bêtes, ses poissons et ce qu'il y a dans le sac.
- Règles : `Collection` ; pages : `Tools/generer_collection.py`.

## 12. Multijoueur et monde persistant

**25/12/2026, validé par l'auteur : on invite, on n'héberge pas.** Chacun joue sa partie et ouvre sa porte quand il veut.

- **Inviter** : menu pause, « Inviter un ami » : les amis connectés, avec leur image. Qui peut entrer : personne, sur invitation, tous mes amis. On peut raccompagner quelqu'un ; il ne revient que si on l'invite de nouveau.
- **Rejoindre** : par l'invitation, ou depuis l'accueil (« Rejoindre un ami ») si la porte est ouverte aux amis. On choisit le personnage qu'on emmène, ou on en crée un.
- L'ami arrive au village. Tant qu'on est deux, le menu pause n'arrête plus le jeu.
- **Aucune dépendance à Steam** : la plateforme fournit les amis, les invitations et la liaison (`ISocialService`, `INetworkTransport`) ; l'adresse IP reste en secours. Pas encore : jouer entre deux plateformes différentes.

**24/12/2026, décision de l'auteur** : « À DEUX » était grisé dans l'accueil ; remplacé le 25/12 par « Rejoindre un ami ». Tout nouveau système se code prêt pour le réseau (hasard à graine, état sauvegardé, règles dans la simulation).

- Jouable à 2 sur serveur dédié.
- Le solo lance un serveur local (modèle Minecraft, Valheim) : un seul code pour le solo et le multi.
- Godot : MultiplayerAPI (ENet) et export « headless » pour le serveur dédié.
- **Rôle du serveur (décidé)** : monde, population et emplacement des monstres, écologie, PNJ et groupes d'aventuriers, quêtes de la guilde, temps, positions des joueurs en exploration, initiative lors d'un engagement, fatigue, sauvegarde.
- **Combats (décidé)** : instanciés et calculés localement sur la machine du joueur. Seul le résultat est envoyé au serveur (monstres tués ou fuite, butin, cartes obtenues, XP du personnage et des cartes, blessures, fatigue, objets consommés, progression de quête).
  - Point de vigilance : le client fait foi en combat, donc la triche est possible. Acceptable entre amis. Garde-fous : graine aléatoire fournie par le serveur (y compris pour la pioche et les drops de cartes), vérification de cohérence.
  - Si les deux joueurs sont dans le même combat : un des deux clients héberge le combat, l'autre s'y connecte.
  - Le serveur « verrouille » les monstres engagés dans un combat.
- **Combat en cours visible et rejoignable (décidé)** :
  - Un combat lancé apparaît sur la carte du monde comme un « combat en cours » (marqueur sur la grande dalle). Un autre joueur peut s'en approcher et le rejoindre : il entre dans la carte de combat instanciée.
  - **Phase de préparation de 30 secondes** au début du combat : chaque joueur choisit sa position de départ parmi les cases de départ de son camp. Un joueur qui rejoint pendant la préparation choisit aussi sa case ; après, il arrive en renfort au début du tour suivant, sur une case de départ libre.
  - **Tours de 30 secondes « façon sablier »** : chaque joueur dispose de 30 s par tour ; les secondes non utilisées sont reportées sur ses tours suivants (jouer vite fait gagner du temps de réflexion pour plus tard). Temps épuisé = fin du tour automatique.
  - Plafond du report (décidé) : 1 minute au plus par tour.
  - Prototype en solo (en place) : préparation de 30 s (case de départ au choix parmi la case prévue et ses voisines, pas au contact d'un ennemi), sablier de 30 s par tour avec report plafonné à 1 min. Le temps ne coule que quand le joueur a la main (pas pendant les animations ni le tour des monstres). Réglages dans `Data/combat_rules.tres`.
  - **Décidé le 16/12/2026 : planification simultanée.** Les deux joueurs composent leur file d'actions (§7.10) **en même temps**, et chacun voit en direct le fantôme et la file de l'autre.
    - Le tour se joue quand les deux ont validé ou quand le sablier est vide.
    - La résolution alterne les actions selon l'initiative ; un aperçu indique si deux actions se gênent (même case visée, cible déjà morte).
    - Pourquoi : on n'attend jamais l'autre, et on peut se coordonner (« je l'immobilise, tu frappes »). C'est le défaut majeur du tour par tour à plusieurs qui disparaît.
  - **Réalisé le 25/12/2026** : dans un combat partagé, chacun joue ses propres cartes.
    - Chacun voit la file de l'autre écrite au-dessus de la sienne, son fantôme doré et son chemin ; une ligne prévient si deux actions se gênent.
    - Chacun choisit sa case de départ ; on commence quand les deux sont prêts, ou au bout du temps. Chacun fait ses parades et ses enchaînements.
    - Tant que l'un des deux tient, le combat continue. En cas de victoire, celui qui est tombé est relevé avec 10 % de ses PV. S'ils tombent tous les deux, l'ami se réveille au village.
    - Si l'ami part, ou a un menu ouvert quand le combat éclate, le jeu joue son héros à sa place.
    - Attaqué loin de l'autre, l'ami mène son combat seul, comme en solo. Il peut aussi attaquer lui-même une bête croisée.
    - Pour le code : un seul ordinateur mène le combat et envoie chaque geste, l'autre le refait et vérifie qu'il obtient le même résultat (`CombatSession.Steps.cs`, `CombatController.Shared.cs`, `WorldController.SharedFight.cs`).
- **Personnage et monde séparés (décidé par l'auteur le 25/12/2026, comme Enshrouded)** : on rejoint le monde de son ami, avec son propre personnage.
  - **Voyagent avec le joueur** : niveau, cartes, équipement, inventaire, bourse, métiers, bestiaire, carte d'aventurier et rang.
  - **Reste chez celui qui reçoit** : l'état du monde, ses compagnies, ses donjons, ses annonces, son heure.
  - **Le monde se souvient de chaque visiteur** : contrats en cours, réputation, cueillette, lieux explorés. Un contrat pris chez un ami y reste, on le retrouve en revenant.
  - Pendant la visite, le monde du visiteur ne bouge pas. Un personnage tout neuf peut commencer chez un ami.
  - Un seul fichier par partie, en deux parts distinctes : personnage et monde ne peuvent pas se désaccorder (`Saves/WorldVisit.cs`).
  - **Contrats** : chacun prend et rend les siens. Un exploit fait ensemble (salle vidée, alpha, repaire) avance ceux des deux. Pas encore : l'ami ne peut pas escorter un marchand.
- **Univers persistant qui vit tout seul.**
  - Sur le serveur dédié, le monde tourne en continu : PNJ, groupes d'aventuriers, économie, monstres, saisons, quêtes.
  - En solo, le monde ne tourne que quand le jeu est lancé. Solution : une simulation de rattrapage au chargement.
- Hébergement gratuit possible : un PC à la maison ou une offre cloud gratuite (à vérifier le moment venu).

## 12 bis. Choix faits par Claude le 14/12/2026 (à valider ou corriger)

L'auteur a demandé de réaliser tout le reste de la liste en tranchant soi-même. Choix retenus, tous réglables dans les données :

- **Mort** : remplacé le 23/12/2026 par le choix du retour (§10.3).
- **Rattrapage** : remplacé le 24/12/2026 par le temps d'absence (§11.7).
- **Consommables et campement** : sac en exploration (touche I ou Tab). Un kit de campement déplace le camp à côté du héros (un seul camp à la fois). La nuit au camp est décrite en §11.6 bis.
- **Équipement (§7.1, §7.7)** : armes en données (`Data/Weapons/`). Avec un bouclier, l'arme ne fournit que 3 cartes au deck, au choix. Changer d'arme est permis partout, depuis le sac ; chaque équipement garde son propre deck (§7.18, qui a remplacé les cartes « mortes » le 26/12/2026). L'arc se tient à deux mains (pas de bouclier).
- **Cartes hybrides (§6)** : débloquées quand deux familles atteignent un niveau. Première : Charge au bouclier (épée + bouclier, niveau 2 chacune).
- **Gros monstre solitaire (§9)** : le Loup alpha (niveau 6, 55 PV) défend un territoire de 3 dalles : il attaque tout intrus vu, quel que soit son niveau. Carte Charge : fonce en ligne droite, +1 dégât par case, un obstacle l'arrête.
- **Statuts (§7.3)** : Venin (−2 PV par tour en main), Entrave (marcher coûte 3×), Toile (attaques +2 PD, marche 2×). Ils diffèrent un peu des idées d'origine (Entrave « déplacement impossible », Toile « se défausse seule ») : à trancher.
- **Aventuriers alliés (§10)** : un groupe en bonne santé à 2 dalles ou moins se joint au combat du héros ; un groupe engagé à la guilde suit le héros et combat avec lui. Les alliés sont joués par l'IA. Le combat est perdu si le héros tombe. Pas de partage du butin pour l'instant.
- **PNJ (§11)** : journée de 20 minutes de jeu ; trois habitants avec emploi du temps (auberge, marché, puits, place, chez eux) et répliques écrites à la main, choisies selon le rang, la quête en cours, le lieu et la nuit.
- **Hauteur (§7.5)** : une ou deux buttes par carte de combat (niveaux 1 ou 2). Surplomb : +1 case de portée par niveau pour les tirs (−1 vers le haut), +1 dégât par niveau.
- **Évolution conditionnelle (§7.2)** : Estoc plongeant, troisième branche d'Estoc, se débloque après 5 Estocs portés depuis une hauteur sur une cible en contrebas.
- **Mémoire des monstres (§9)** : après 2 coups préparés encaissés, une espèce apprend à les esquiver (sauvegardé).
- **Monde en chunks (§5)** : chunks de 10 × 10 dalles, bloc de 3 × 3 chargé autour du héros. La zone faite à la main (rayon 9) reste au centre ; au-delà, terrain procédural (bruit : forêts, lacs, rochers, collines) et 0 à 2 repaires par chunk, plus forts loin de l'origine (+1 niveau tous les 12 dalles). Le monde est infini et identique pour une même graine.
- **Directeur du monde** (demande du 14/12/2026) : toutes les 30 s de jeu, il recense les monstres. Les meutes font des petits jusqu'à 3 par repaire (pas les solitaires territoriaux). Une espèce en surnombre (3 de plus que ses repaires) fait apparaître à la guilde une quête « Abattage », retirée à l'équilibre. Un objet qui manque au marché (prix ×1,4) fait apparaître une quête « Pénurie ». Les groupes anéantis périssent pour de bon ; la guilde en forme d'autres (3 groupes visés, noms générés).
- **Marché** : vendre un objet fait baisser son cours (−6 % par unité), en acheter le fait monter, borné entre ×0,4 et ×2 ; retour lent à l'équilibre (demi-vie ≈ 7 min). Les aventuriers revendent aussi leur butin.
- **Monstres vétérans** (demande du 14/12/2026) : un monstre qui tue le héros (+2 niveaux) ou un groupe (+1) gagne un titre (« tueur de… », « le Redouté », « le Fléau »), +15 % de PV par niveau, et évolue au bout de 3 niveaux (loup → loup alpha, slime → limon venimeux). Le tuer éteint la lignée. **Brevet** : le « Nemesis system » appartient à Warner Bros (pas Disney), brevet américain valable jusqu'en 2036. On reste volontairement loin de son cœur (hiérarchie de capitaines, luttes de pouvoir, souvenirs dialogués) ; à faire vérifier par un juriste avant une sortie commerciale.
- **Multijoueur à deux (§12), première version** : l'hôte fait tourner le monde, l'invité y amène son héros et sa progression (ENet, port UDP 24680 ; bouton « À deux » du menu). L'invité se joint aux combats de l'hôte à 2 dalles ou moins, et y joue lui-même depuis le 25/12/2026 (§12). Invitations par Steam : voir le début du §12 (25/12/2026).

## 13. Questions ouvertes

- **Croyances (30/12/2026, demandé par l'auteur, réalisé)** : un sanctuaire couvert d'Élumine à la Croisée et à Combegrise, un grand avec sa statue géante à Hautegarde (`Scenes/Town/Parts`, `VillageResource.Sanctuary`) ; on y entre, le toit s'efface, et quelques habitants y passent chaque jour. Loin des villages vivants, des haltes à ciel ouvert au bord des routes ; cinq sortes de petits autels, chacun sur son terrain (`Data/Shrines/*.tres`, `Shrines.Place`). Élumine : une visite par jour et par lieu. Un sanctuaire ou une halte rend 10 d'endurance ; un autel, contre une pièce de cuivre, dit où trouver une plante, du poisson, un filon, un lieu pas encore vu, ou le temps qui vient. Jamais de force ni de carte. Noms et histoire : `Docs/lore.md`, §6 bis.
- **Bénédictions des petits dieux (30/12/2026, demandé par l'auteur, réalisé)** : contre l'offrande, une bénédiction mineure dans le domaine du dieu, pour une journée entière. **Une fois par jour et par dieu**, quel que soit l'autel ; celles de dieux différents se cumulent. Elles suivent le personnage, jamais le monde : à deux, chacun a les siennes. Racines : +1 sur les 3 prochaines plantes ou bûches ; Dormeuse : le poisson mord deux fois plus vite, bande plus large d'un quart ; Vieux Têtu : +1 sur les 3 prochains filons ; Sans-Semelle : marcher fatigue deux fois moins ; Siffleuse : ouïe et flair des bêtes réduits d'un quart. Aucune ne touche au combat. En cours, elles tiennent sur une ligne sous le portrait. (`Blessings.cs`, `Data/Shrines/*.tres`.)
- **Chemins (30/12/2026, demandé par l'auteur, réalisé)** : la grand-route relie les villages, avec ses ornières, et s'élargit vers la capitale ; ses 170 derniers mètres se couvrent de pavés, épars d'abord. Les chemins des villages morts s'effacent par endroits. Le chemin arrive jusqu'à la porte. Embellir une route ne déplace rien dans une partie commencée (`RoadTrack`, `TerrainRelief.IsOnRoad`).
- **Places des bâtiments (30/12/2026, demandé par l'auteur, réalisé)** : chaque porte a au moins 1,6 m de libre devant elle ; les contrôles le vérifient dans tous les villages.
- **Idées de combat (25/12/2026)** : refusé par l'auteur : viser une partie du corps (« trop faciliter les combats »), les pièges et la chasse préparée.

- Pendant qu'un joueur est en combat, le monde continue-t-il de tourner pour l'autre joueur (oui a priori) ? Le joueur en combat est-il visible et vulnérable sur la carte ?
- Le monde est-il généré de façon procédurale, fait à la main, ou un mélange ?
- Fatigue : la magie consomme-t-elle la même barre ?
- Système de cartes : voir §7.7.
- Guilde et groupes d'aventuriers : voir §10.

## 13 bis. Objectif : un accès anticipé payant sur Steam (31/12/2026, décidé par l'auteur)

- **Au moins 2 heures de jeu, idéalement 10.** À savoir : Steam rembourse sous 2 heures *jouées*, quelle que soit la longueur du jeu. Ce sont donc
  les deux premières heures qui doivent donner envie de continuer.
- **Garde et coups préparés sont la signature du combat (décidé)** : un choix du joueur à chaque tour, attaque, défense ou les deux, jamais
  un hasard. État au 31/12 : ce sont des cartes, donc il faut les avoir prises et piochées ; la lance n'a aucune garde ; bâton, dague,
  poings et bouclier n'ont aucun coup préparé.
- **Relevé des pages Steam le 31/12/2026** : Slay the Spire 2 (accès anticipé, 22,99 €), Stoneshard (accès anticipé, 24,99 €, 20 à 30 h annoncées, démo, 70 succès),
  Wartales (34,99 €), For The King II (24,99 €, plus de 30 h annoncées), Battle Brothers (29,99 €).
- **Ce qui manque à Ponderis** : une fin de chapitre, des quêtes variées (65 au tableau, mais deux sortes : 44 chasses, 21 récoltes), les étages des cinq autres
  donjons, des parties longues jouées par d'autres, succès et sauvegarde en ligne Steam, configuration minimale, démo.
- **À déclarer à Steam** : le contenu livré fait avec une IA (dessins de l'introduction, quelques modèles, textes et traduction).

## 14. Prochaine étape proposée

**Mise à jour du 16/12/2026 : priorités retenues par l'auteur**, dans cet ordre :

1. Ressenti (§4.1) : arrêt sur image, tremblement, chiffres de dégâts, particules, sons, rythme accéléré. **Première version faite le 16/12/2026** : réglages dans `Data/combat_rules.tres` (groupe « Ressenti ») et dans l'apparence de chaque monstre (couleur des éclats, corps mou, hauteur des sons) ; sons synthétisés en attendant de vrais enregistrements ; touche V = combat rapide ; options « tremblements » et « combat rapide » dans la pause. Pas encore fait : monstres qui jouent en même temps.
2. Cartes vivantes, jauge d'XP partout, écran Deck (§7.12). **Faite le 16/12/2026** : main en éventail (survol, glisser vers la cible avec flèche courbe, carte jouée qui s'envole, carte trop chère qui tremble), jauge d'XP sur les cartes (main, camp, deck), gains animés dans l'avis de fin, écran Deck en consultation (touche C, en exploration). **Deck en combat (25/12/2026)** : même touche (C), pendant la préparation ou son tour. Il dit où est chaque carte (prévue, en main, à la ceinture, dans la pioche, défaussée) sans révéler l'ordre de la pioche. Le sablier continue de couler, et la fenêtre l'affiche.
3. File d'actions avec fantôme, aperçu exact et barre d'initiative (§7.10), testée seule avant la suite. **Faite le 16/12/2026** : voir les choix en fin de §7.10. File réordonnable depuis le 25/12/2026. Pas encore : aperçu des réactions ennemies (§7.11).
4. Parade et esquive pendant le tour ennemi, puis enchaînements offensifs (§7.11). **Faite le 16/12/2026** : voir les choix en §7.11. Esquive et liste des enchaînements (écran Deck, camp et combat : prêts, à débloquer, ou « ? ? ? » pour les cachés) faites le 25/12/2026.
5. Hameau visitable (§11.1). **Première version faite le 17/12/2026** : voir la fin de §11.1.

*Étape d'origine (vertical slice, en grande partie réalisée) :*

Une petite version jouable (vertical slice) : quelques chunks hexagonaux 3D avec brouillard de guerre, un petit lieu sûr (feu de camp où composer son deck et se reposer), le héros qui se déplace lentement en temps réel, deux types de monstres placés par le serveur local avec une vraie IA et une perception (aggro, évitement si moral bas), un combat au tour par tour sur une carte tirée de la grande dalle où il éclate, avec Points de Décision, deck de 3 cartes choisies parmi les 6 de l'épée, main de 6, cases de fuite, moral plafonné selon l'écart de niveau, et une barre de fatigue avec ses paliers.

Côté cartes : l'Épée en bois et ses 6 cartes avec XP et une première évolution à 2 branches, 2 à 3 cartes par monstre dont au moins une carte de statut, 1 carte de compétence rare, et au moins un palier de niveau qui ajoute un emplacement de deck. La guilde vient à une étape ultérieure.

Assets correspondants : voir `plan-de-production.md`, étape 1.
