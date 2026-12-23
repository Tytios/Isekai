# Charte graphique

Rédigée par Claude le 10 décembre 2026, à valider par l'auteur. Elle fixe l'identité visuelle
de l'interface et la façon dont elle cohabite avec le monde 3D.

## 1. Intention

**Inspiration revendiquée : l'esthétique des manhwas d'éveil et de chasseurs** (Solo Leveling en
tête) : des fenêtres « système » froides et lumineuses qui se superposent au monde, un contraste
fort entre l'obscurité et la lumière bleue, la sensation qu'une puissance invisible note et
récompense chaque progrès. Cela colle à notre vision : partir de rien, monter lentement, chaque
gain se mérite et s'affiche comme un événement.

**Ce qu'on reprend : une ambiance, pas des éléments.**

| On s'en inspire | On ne copie pas |
|---|---|
| Fenêtres translucides sombres à bord lumineux | La forme exacte des fenêtres de l'œuvre, ses logos, ses icônes |
| Bleu électrique sur fond nuit, touches de violet pour le rare et le menaçant | Ses phrases cultes et son vocabulaire (« Arise », « Player », « [System] » tel quel) |
| Notifications brèves et solennelles qui annoncent un gain | Ses personnages, ses portails, ses designs de monstres |
| Typographie nette, majuscules espacées | Sa police et sa mise en page de titres |

Notre signature propre : **l'hexagone** (la grille du jeu) comme motif récurrent, des boutons
en **parallélogramme** et un **monde low poly à facettes** veiné de cristaux bleus. Le nom diégétique de ces fenêtres (ce qui « parle » au héros) relève du lore : à
définir par l'auteur. En attendant, les en-têtes neutres sont du type `[ AVIS ]`, `[ COMPÉTENCE ]`,
`[ ALERTE ]`.

## 2. Palette

| Rôle | Nom | Hex | Usage |
|---|---|---|---|
| Fond profond | Abîme | `#070A12` | Fonds d'écran de menu, arrière des fenêtres |
| Panneau | Nuit | `#0D1424` (≈ 80 % d'opacité) | Fenêtres système, cadres |
| Accent principal | Bleu d'éveil | `#3FA9FF` | Bordures, sélection, progression, PD |
| Lueur | Halo | `#7FD0FF` | Survol, halos, particules |
| Texte fort | Givre | `#CFEFFF` | Titres, chiffres importants |
| Texte courant | Brume | `#DCE6F2` | Corps de texte |
| Texte secondaire | Cendre | `#8C9BB0` | Aides, légendes, informations de plateforme |
| Rare / menace | Améthyste | `#8A5CFF` | Cartes de compétence rares, monstres d'élite, évolutions |
| Danger | Braise | `#FF4D5E` | PV bas, cases de fuite (à 25 % d'opacité = « rouge pâle »), cartes de statut |
| Récompense | Or | `#FFC857` | Rang, butin, montée de niveau |

Règles : un écran utilise **un seul accent dominant** (le bleu), le violet et l'or sont réservés
aux moments rares, pour garder leur impact. Pas de blanc pur ni de noir pur.

## 3. Typographie

- **Police : Exo 2** (Natanael Gama, Google Fonts, licence SIL OFL 1.1, acceptée par l'auteur le
  10/12/2026). Fichier variable `Assets/Fonts/Exo2/Exo2-Variable.ttf` : graisse 500 pour le texte,
  800 pour le titre. Accents français complets, dessin géométrique net, dans l'esprit « système ».
- **Titres** : majuscules, très espacées, lueur bleue.
- **En-têtes de fenêtre** : petites majuscules espacées, couleur accent, sous une bannière illustrée ; les crochets ne servent plus qu'aux annonces brèves.
- **Corps** : casse normale, lisible, jamais en dessous de 16 px à 1600×900.

## 4. Formes et composants

- **Fenêtre système** : fond Nuit translucide, bordure fine (1 px) Bleu d'éveil, halo extérieur
  diffus, coins presque vifs (rayon 2 px), séparateur lumineux sous l'en-tête.
- **Bouton** : parallélogramme (inclinaison légère), fond sombre, bordure fine. Au survol ou au
  focus : bordure plus vive, halo, fond bleuté. Enfoncé : fond Bleu d'éveil à 35 %.
- **Motif hexagonal** : grille fine et discrète en fond de menu, cases qui s'allument
  ponctuellement. Le même hexagone servira aux cases du monde et aux icônes de cartes.
- **Particules** : quelques points lumineux qui montent lentement (« mana » ambiante), jamais
  plus d'une trentaine à l'écran.

Le thème Godot qui applique ces règles est `Assets/UI/isekai_theme.tres` (thème par défaut du
projet). Variantes disponibles : `TitleLabel`, `HeaderLabel`, `NoticeLabel`, `MutedLabel`,
`SystemWindow`. `Row`, `ActiveRow`, `SectionLabel`, `WindowTitle`. Le fond animé est le shader `Assets/UI/menu_background.gdshader`.

**Habillage des menus (23/12/2026)** : chaque fenêtre a sa bannière peinte (`Assets/Textures/Menus/`,
recadrée à l'affichage, jamais modifiée), des coins ornés, une brume animée et un curseur de sélection
qui glisse. Code commun : `WindowDressing`. Tout se parcourt à la souris ou au clavier.

## 5. Mouvement

- Ouverture d'une fenêtre : fondu rapide (≈ 0,2 s), puis le texte s'écrit comme une notification
  (≈ 0,8 s).
- Notification de gain (niveau, carte, compétence) : apparition brève et solennelle, son court
  (à choisir), disparition seule après quelques secondes.
- Pas d'animation gratuite : chaque mouvement annonce une information.

### 5.1 Combat et cartes (16/12/2026, voir notes de conception §4.1, §7.10 à §7.12)

« Pas d'animation gratuite » ne veut pas dire « figé » : en combat, chaque action doit répondre
tout de suite.

- **Cartes en main** :
  - éventail légèrement courbé ;
  - au survol : la carte se soulève et grossit (≈ ×1,25 en 0,08 s), ses voisines s'écartent ;
  - au glisser : flèche courbe Bleu d'éveil jusqu'à la cible ;
  - jouée : elle file vers la barre d'actions ;
  - trop chère : grisée, petit tremblement si on insiste.
- **Jauge d'XP** : fin trait Bleu d'éveil en bas de chaque carte. Elle se remplit en douceur en fin
  de combat, et la carte éclate de lumière quand elle monte de niveau.
- **Fantôme** : silhouette du héros en Bleu d'éveil translucide (≈ 40 %), contour lumineux.
- **Barre d'actions** (bas) et **barre d'initiative** (haut) : vignettes hexagonales, fenêtres
  système de la charte.
- **Impact** : arrêt sur image bref, tremblement de caméra, flash blanc de la cible. Chiffres de
  dégâts en Exo 2 gras, qui jaillissent et retombent : blanc pour les dégâts, Bleu d'éveil pour le
  bloc, vert pour le poison, or pour un coup parfait.
- **QTE** (parade, esquive, enchaînement) : anneau Bleu d'éveil qui se resserre sur la cible ; cercle
  doré au moment parfait ; mention « PARFAIT » brève, à la façon d'une notification système.

## 6. Le monde 3D

- **Style des modèles (22/12/2026)** : low poly « première PlayStation », facettes franches, aplats de
  couleur sans texture, proportions humaines réalistes (6 à 7 têtes). Environ 1 500 à 1 800 triangles
  par personnage, 1 200 pour un loup, moins de 300 pour un slime ou une arme.
- **Mélange avec l'ambiance d'éveil** : tissus, cuirs et pierres sombres et froids ; un seul accent
  lumineux par modèle, en Bleu d'éveil (yeux, cristaux, gorge d'une lame, ourlet d'une robe).
  L'améthyste signale le rare ou le menaçant (loup alpha, limon venimeux, Nell l'Ombre).
- Les créatures ordinaires gardent une couleur lisible de loin (slime vert, comme son portrait).
- Palette commune dans `Tools/blender/atelier.py` (êtres et armes) et `generer_decor.py` (décor).
- L'interface et les effets de jeu (sélection de case, portée, cases de fuite, intentions
  ennemies) utilisent la palette froide ci-dessus : ce qui est « système » se voit au premier
  coup d'œil.
- Ambiance : lumière légèrement froide, brouillard bleuté au loin, ombres franches. Le combat
  assombrit légèrement le décor pour faire ressortir les fenêtres.
- **Ton adulte (23/12/2026)** : couleurs désaturées, contrastes forts, brume, nuits vraiment sombres
  trouées de lumières chaudes. On veut un groupe qui part à l'aventure, pas une bande dessinée pour enfants.
- **Signes de la traque** : cône de vision Bleu d'éveil, puis Or quand la créature se méfie ; « ! » Braise.
- Pas de faces superposées dans les modèles (scintillement) : nettoyage systématique dans les scripts Blender.
- **Animations des humains (23/12/2026)** : tout le corps doit vivre. En marche et en course, bassin et épaules
  tournent en sens opposés ; jamais un buste figé sur des jambes qui bougent. Trois allures (marche, course,
  sprint), transférées par `Tools/blender/allures.py`.

### 6.1 Contour des objets interactifs (23/12/2026, demandé par l'auteur)

- Un trait souligne la silhouette de tout ce avec quoi on peut interagir : **Or** pour ce qui se ramasse, **Halo** pour les gens, le feu, les étals et les panneaux, **Braise** pour un monstre à portée d'attaque.
- **Fin** (2 px) à proximité ; **épais et animé** (4 px) sur l'objet que la touche « interagir » vise. Un seul objet (ou groupe) épais à la fois.
- L'épaisseur est en pixels : la même de près et de loin. Plus loin que le contour, un losange Or signale les ressources.
- Code : `Contour.cs` et `Assets/Shaders/contour.gdshader`.
