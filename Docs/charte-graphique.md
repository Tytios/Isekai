# Charte graphique

Rédigée par Claude le 10 décembre 2026. Version du 23 décembre 2026, **demandée par l'auteur** : le mélange de
la première charte (fenêtres d'éveil bleu nuit, dans l'ambiance de Solo Leveling) et du parchemin d'aventurier.

## 1. Intention

**Un parchemin éveillé.** Les fenêtres et les cartes sont de vieilles feuilles, pliées, usées, déchirées… mais
couleur de nuit, écrites à l'encre lumineuse, et **une lueur bleue court le long de leur déchirure**. C'est
l'objet d'un aventurier, animé par une puissance invisible qui note et récompense chaque progrès.

**Deux sortes de papier, à ne pas confondre :**

- le parchemin **bleu nuit et lumineux** parle au nom de la puissance qui observe le héros : menus, cartes, avis ;
- le papier **beige et ordinaire** est écrit par des gens : quêtes, petites annonces. Il ne luit jamais.

Des manhwas d'éveil, on reprend une ambiance (nuit, lumière bleue, solennité), **jamais** la forme exacte des
fenêtres, les phrases cultes, les logos, les personnages ou les monstres. Signature propre : le parchemin
déchiré, l'**hexagone** en filigrane, un monde **low poly à facettes**.

## 2. Palette

| Rôle | Nom | Hex | Usage |
|---|---|---|---|
| Fond profond | Abîme | `#070A12` | Fonds d'écran, creux des cases |
| Feuille | Nuit | `#050810` à `#26344F` | Parchemin, du creux des plis aux zones usées |
| Accent principal | Bleu d'éveil | `#3FA9FF` | Lueur, bordures, progression |
| Survol, choix | Halo | `#7FD0FF` | Survol, curseur, visée, PD |
| Texte fort | Givre | `#CFEFFF` | Titres, noms de cartes |
| Texte courant | Brume | `#DCE6F2` | Corps de texte |
| Texte secondaire | Cendre | `#99ABC4` | Aides, légendes |
| Récompense | Or | `#FFC857` | Primes, carte choisie, utilitaires de ceinture |
| Rare / menace | Améthyste | `#9E70FF` | Cartes de statut, élite, évolutions |
| Danger | Braise | `#FF4D5E` | PV, ennemis, cases de fuite, manques |

En code : `Inks` (une seule liste). Un seul accent dominant par écran, le bleu ; l'or et l'améthyste restent rares.

## 3. Typographie

- **Titre du jeu et grands titres d'écran : Exo 2**, gras, très espacé, lueur bleue.
- **Titres de fenêtre : Caveat Brush** à lueur bleue. **Texte et boutons : Patrick Hand.** Exo 2 prend le relais
  pour les signes absents (◆, →).
- **Quêtes** : trois écritures selon l'auteur (Marck Script, Patrick Hand, Caveat Brush).
- Toutes sous licence SIL OFL 1.1, voir `CREDITS.md`. Taille courante : 18 à 23 px à 1600×900, jamais moins de 15.
- Couleur d'un texte : `label.Tint(...)`, pas `Modulate`.

### 3.1 Concision (28/12/2026, demandé par l'auteur)

L'auteur est de ces joueurs qui passent les textes trop longs. Une fenêtre se comprend en deux secondes :

- **Une phrase, une blague.** Une centaine de signes au plus pour un papier de quête, une demande ou un étal, un peu plus
  pour une scène d'histoire. On coupe la mise en place, jamais la chute.
- **Les chiffres en images.** Ce qu'il faut réunir se montre (`MenuNeed` : icône, « 2 / 8 »), il ne se répète pas dans le texte.
- **Rien d'inutilisable à l'écran.** Pas de bouton pour ce qui est fait ou pas encore ouvert : un compte ou une ligne suffit.
- **Le détail à la demande.** Prix, conditions, précisions : seulement pour le choix désigné. Pas de mode d'emploi permanent.
- **Sept boutons au plus** (`ChoiceMenu`), au-delà la liste défile. Six touches au plus dans la barre du bas, le reste en pause.
- **Un bouton = une icône et un ou deux mots** (31/12/2026, demandé par l'auteur), un prix en plus s'il y en a un
  (« SOUPE  ·  3 »). Le reste va dans la précision (`MenuChoice.Hint`), montrée au survol. Les noms propres restent entiers.
- **Une réserve = une barre** (31/12/2026, demandé par l'auteur) : vie, endurance, mana, expérience et poids en `VitalRow`, le
  chiffre écrit dedans. Le temps d'un combat est un sablier (`Hourglass`), rouge sous dix secondes.
- **Le but d'abord** sur un papier de quête : en gros et souligné.

## 4. Formes et composants

`WindowDressing.Dress(fenêtre, Look)` habille toute fenêtre :

- **Page** (menus) : feuille posée sur une couverture de cuir sombre cousue de bleu, ferrures d'acier à cristal,
  deux pointes de lumière autour du choix.
- **Panel** (panneaux de jeu) : la feuille seule.
- **Note** (avis, propositions) : feuille scellée d'un cristal.

La lueur :

- la déchirure luit doucement et respire ; deux traits de lumière se poursuivent autour de la feuille ;
- la grille hexagonale affleure en filigrane là où ils passent.

**Cartes** (`CardSheet`) : même parchemin, lueur bleue ; dorée pour un utilitaire de ceinture ou une carte
choisie, améthyste pour un statut. Vive au survol, presque éteinte quand la carte est indisponible.

**Illustrations** : leurs couleurs restent, leurs bords se fondent dans la feuille (`MenuBanner.Paint`).
**Boutons** : trait fin aux coins inégaux ; survol : halo ; choisi : rempli de bleu.

Le thème `isekai_theme.tres` est fabriqué par `Tools/generer_theme.py` : modifier le script, pas le fichier.
Shader : `notebook.gdshader`, qui partage l'usure du papier avec le tableau de quêtes (`paper_look.gdshaderinc`).
Le fond animé du menu principal est `Assets/UI/menu_background.gdshader`.

### 4.1 Planches dessinées (24/12/2026)

- Encre noire et lavis gris, aplats taillés en facettes, **une seule couleur vive par case** : aucune pour la première vie,
  bleu d'éveil pour l'entité, ambre pour la famille.
- Cases aux bords déchirés dont le liseré luit de cette couleur (`comic_panel.gdshader`) ; une case lue s'assombrit.
- Le visage du héros n'est jamais montré ; aucun mot ne dit son genre.
- Texte sous la page, une ou deux phrases courtes.

## 5. Mouvement

- Une fenêtre s'ouvre en fondu rapide (≈ 0,2 s), ses coins se posent.
- Notification de gain : brève, son court, disparition seule après quelques secondes.
- Pas d'animation gratuite : chaque mouvement annonce une information.

### 5.0 Écran de chargement (24/12/2026, demandé par l'auteur)

- Il répond dès le clic, sur le fond bleu nuit de l'accueil. Un sceau hexagonal se trace trait par trait et une barre de parchemin déchiré se remplit d'encre lumineuse.
- La barre avance toujours, jamais en arrière : entre deux nouvelles du moteur, elle glisse vers la fin de l'étape en ralentissant.
- Sous la barre : ce qui se prépare, puis une phrase du monde (`Data/loading_lines.tres`), utile ou drôle.
- Au retour d'une longue absence, le titre dit combien de jours ont passé, le sceau tourne plus vite et chaque jour s'écrit sous la barre.
- Le monde commence à se lire pendant que le joueur est au menu.

### 5.1 Combat et cartes (16/12/2026, voir notes de conception §4.1, §7.10 à §7.12)

« Pas d'animation gratuite » ne veut pas dire « figé » : en combat, chaque action doit répondre
tout de suite.

- **Cartes en main** :
  - éventail légèrement courbé ;
  - au survol : la carte se soulève et grossit (≈ ×1,25 en 0,08 s), ses voisines s'écartent ;
  - au glisser : flèche courbe Halo jusqu'à la cible ;
  - jouée : elle file vers la barre d'actions ;
  - trop chère : grisée, petit tremblement si on insiste.
- **Jauge d'XP** : fin trait Bleu d'éveil en bas de chaque carte. Elle se remplit en douceur en fin
  de combat, et la carte éclate de lumière quand elle monte de niveau.
- **Fantôme** : silhouette du héros en Bleu d'éveil, translucide.
- **Barre d'actions** (bas) et **barre d'initiative** (haut) : vignettes encadrées.
- **Impact** : arrêt sur image bref, tremblement de caméra, flash blanc de la cible. Chiffres de
  dégâts en grosses lettres, qui jaillissent et retombent : blanc pour les dégâts, Halo pour le
  bloc, vert pour le poison, or pour un coup parfait.
- **QTE** (parade, esquive, enchaînement) : anneau Halo épais qui se resserre sur une large bande
  **Or** fixe au cœur clair (le geste parfait) ; éclat doré à l'annonce, onde et étincelles si c'est réussi.
- **Touche « interagir »** (`KeyBadge`, 29/12/2026) : jamais de phrase en bas de l'écran. La touche est dans un hexagone Abîme
  posé sur l'objet, avec **un seul mot** (« Cueillir »), qui disparaît après cinq fois (`ActionHabits`). Bord Or pour ce qui se
  ramasse, Halo pour ce qu'on utilise, Braise pour une bête ; une lueur tourne sur le bord quand la touche se garde appuyée,
  et il se remplit. Seuls restent les noms utiles : la bête et son niveau (en rouge si elle est plus forte), le donjon.
- **Consigne et quêtes suivies** (`ObjectiveLine`, `QuestPanel`) : sous le cadre du héros, un fil bleu et quelques mots ; le
  compte en petits hexagones d'or (au-delà de six, en chiffres). Elles s'effacent après sept secondes et reviennent quand la
  quête avance ou en fermant le carnet ; la consigne du débutant, elle, reste. Une touche s'y écrit entre crochets.

## 6. Le monde 3D

- **Style des modèles (24/12/2026)** : low poly à grands plans francs, un peu carré mais soigné. Référence : le minotaure
  et la guerrière à l'épée (`plan-de-production.md`, « Refonte des modèles »). Aplats de couleur sans texture, cheveux
  en grosses masses, visages à peu de plans avec lèvres et yeux colorés, proportions humaines (6 à 7 têtes).
  Les facettes jouent sur la lumière, jamais sur la teinte : pas d'arlequin.
- **Mélange avec l'ambiance d'éveil** : tissus, cuirs et pierres sombres et froids ; un seul accent
  lumineux par modèle, en Bleu d'éveil (yeux, cristaux, gorge d'une lame, ourlet d'une robe).
  L'améthyste signale le rare ou le menaçant (loup alpha, limon venimeux, Nell l'Ombre).
- Les créatures ordinaires gardent une couleur lisible de loin (slime vert, comme son portrait).
- Palette commune dans `Tools/blender/atelier.py` (êtres et armes) et `generer_decor.py` (décor).
- L'interface et les effets de jeu (sélection de case, portée, cases de fuite, intentions
  ennemies) utilisent la palette ci-dessus : ce qui est « système » se voit au premier coup d'œil.
- Ambiance : lumière légèrement froide, brouillard bleuté au loin, ombres franches. Le combat
  assombrit légèrement le décor pour faire ressortir les fenêtres.
- **Ton adulte (23/12/2026)** : couleurs désaturées, contrastes forts, brume, nuits vraiment sombres
  trouées de lumières chaudes. On veut un groupe qui part à l'aventure, pas une bande dessinée pour enfants.
- **Signes de la traque** : cône de vision Bleu d'éveil, puis Or quand la créature se méfie ; « ! » Braise.
- Pas de faces superposées dans les modèles (scintillement) : nettoyage systématique dans les scripts Blender.
- **Animations des humains (23/12/2026)** : tout le corps doit vivre. En marche et en course, bassin et épaules
  tournent en sens opposés ; jamais un buste figé sur des jambes qui bougent. Trois allures (marche, course,
  sprint), transférées par `Tools/blender/allures.py`. **Depuis le 28/12/2026, elles se mélangent en continu selon la vitesse**
  (`StrideBlend`, `StrideLadder`) : posture, longueur du pas et cadence suivent ensemble ; à quatre pattes, le passage d'une allure
  à l'autre est bref, car un mélange tenu longtemps donnerait une démarche qui n'existe pas.
- **Gestes de combat** (`Tools/blender/combats.py`, `quatre_pattes.py`, `betes_a_part.py`) : on arme lentement, le coup part vite,
  on revient en garde. **Il porte toujours à la moitié du clip** (le jeu cale dessus dégâts et parade). Chaque famille a sa
  façon de se tenir : gobelins ramassés, brutes pesantes, loup-garou courbé, spectre et liche qui glissent, morts-vivants traînants.
  Le coup reçu dépend du côté d'où il vient et de sa force ; il y a plusieurs façons de tomber.

### 6.1 Contour des objets interactifs (23/12/2026, demandé par l'auteur)

- Un trait souligne la silhouette de tout ce avec quoi on peut interagir : **Or** pour ce qui se ramasse, **Halo** pour les gens, le feu, les étals et les panneaux, **Braise** pour un monstre à portée d'attaque.
- **Fin** (2 px) à proximité ; **épais et animé** (4 px) sur l'objet que la touche « interagir » vise. Un seul objet (ou groupe) épais à la fois.
- L'épaisseur est en pixels : la même de près et de loin. Plus loin que le contour, un losange Or signale les ressources.
- Code : `Contour.cs` et `Assets/Shaders/contour.gdshader`.
